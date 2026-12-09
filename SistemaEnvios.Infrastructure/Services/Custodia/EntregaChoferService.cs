using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Envios;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

public sealed class EntregaChoferService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    ITransporteService transportes,
    SemaforoEtapaService semaforos) : IEntregaChoferService
{
    private const string YaEntregado = "El envío ya fue entregado al chofer; esperando su confirmación.";

    /// <summary>
    /// Entrega el envío al chofer de su transporte. Si el envío espera chofer (sin transporte), el
    /// chofer se elige aquí: se registra el transporte institucional con él y se entrega, todo o
    /// nada. Registrarlo pasa por CrearAsync, con su regla de la ruta de hoy; con un transporte ya
    /// registrado la entrega no mira la ruta.
    /// </summary>
    public async Task<Result<EntregaChoferEstadoResponse>> EntregarAsync(
        int envioId, EntregarAChoferRequest request, CancellationToken ct = default)
    {
        if (!await db.Envios.AnyAsync(x => x.EnvioId == envioId, ct)) return Fallo("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return Fallo(enAlcance.Error!, enAlcance.ErrorType);

        var transporte = await db.Transportes.AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .Select(x => new { ChoferId = x.Interno == null ? (int?)null : x.Interno.ChoferInternoId })
            .FirstOrDefaultAsync(ct);
        if (transporte is not null)
        {
            // Un transporte privado no tiene chofer: EntregarInternoAsync dice que no es institucional.
            if (request.ChoferInternoId is int elegido && transporte.ChoferId is int actual && elegido != actual)
                return Fallo("El envío ya tiene chofer. Para cambiarlo use Cambiar chofer.", ErrorType.Validation);
            return await EntregarInternoAsync(envioId, request, tokenSalida: null, ct);
        }
        if (request.ChoferInternoId is not int choferId)
            return Fallo("El envío no tiene chofer. Elija el chofer que se lo lleva.", ErrorType.Validation);

        var tipoInterno = await TipoInstitucionalAsync(ct);
        if (tipoInterno is null) return Fallo("No hay un tipo de transporte institucional activo.", ErrorType.Conflict);

        Result<EntregaChoferEstadoResponse>? entrega = null;
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                var creado = await transportes.CrearAsync(new Application.DTOs.Transportes.CrearTransporteRequest
                {
                    EnvioId = envioId,
                    TipoTransporteId = tipoInterno.Value,
                    ChoferInternoId = choferId
                }, ct);
                if (creado.IsFailure) throw new OperacionRevertida(Result.Failure(creado.Error!, creado.ErrorType));
                entrega = await EntregarInternoAsync(envioId, request, tokenSalida: null, ct);
                if (entrega.IsFailure) throw new OperacionRevertida(Result.Failure(entrega.Error!, entrega.ErrorType));
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Fallo(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Fallo("El envío cambió mientras se guardaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        return entrega!;
    }

    /// <summary>El tipo de transporte institucional activo: con él sale todo envío entregado a un chofer interno.</summary>
    private Task<int?> TipoInstitucionalAsync(CancellationToken ct) =>
        db.TiposTransporte.AsNoTracking()
            .Where(x => x.Activo && x.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
            .OrderBy(x => x.TipoTransporteId).Select(x => (int?)x.TipoTransporteId).FirstOrDefaultAsync(ct);

    /// <param name="tokenSalida">El QR de la salida si el envío se entrega junto con otros; null si va solo.</param>
    private async Task<Result<EntregaChoferEstadoResponse>> EntregarInternoAsync(
        int envioId, EntregarAChoferRequest request, Guid? tokenSalida, CancellationToken ct)
    {
        if (request.Observaciones?.Length > 2000)
            return Fallo("Las observaciones no pueden exceder los 2000 caracteres.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envio = await db.Envios.Include(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.EnvioId == envioId, ct);
        if (envio is null) return Fallo("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return Fallo(enAlcance.Error!, enAlcance.ErrorType);

        var transporte = await db.Transportes
            .Include(x => x.TipoTransporte)
            .Include(x => x.Interno!).ThenInclude(x => x.ChoferInterno)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId, ct);
        if (transporte is null)
            return Fallo("No se puede entregar un envío sin transporte registrado.", ErrorType.Conflict);
        if (transporte.TipoTransporte.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional || transporte.Interno is null)
            return Fallo("Este envío no utiliza transportación institucional.", ErrorType.Conflict);

        // Antes que el estado: si el envío ya está con un chofer, eso es lo que hay que decir.
        var activa = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.EnvioId == envioId && x.Activa).Select(x => (ResultadoAsignacionChoferEnum?)x.Resultado)
            .FirstOrDefaultAsync(ct);
        if (activa == ResultadoAsignacionChoferEnum.Pendiente) return Fallo(YaEntregado, ErrorType.Conflict);
        if (activa is not null) return Fallo("El envío ya está a cargo del chofer.", ErrorType.Conflict);
        if (!ListoParaEntregar(envio))
            return Fallo("El envío no está listo para entregarse al chofer.", ErrorType.Conflict);
        // La filial de destino alcanza su envío de vuelta, pero el envío está en Transportación:
        // entregarlo es de quien lo tiene delante.
        if (envio.Direccion == DireccionEnvioEnum.HaciaFilial
            && await alcance.ResolverPerfilAsync(ct) == Application.Interfaces.Security.PerfilAlcance.Filial)
            return Fallo("En la vuelta, quien entrega el envío al chofer es Transportación.", ErrorType.Forbidden);
        if (!await db.EnvioEquipos.AnyAsync(x => x.EnvioId == envioId, ct))
            return Fallo("No se puede entregar un envío sin equipos.", ErrorType.Conflict);
        var chofer = transporte.Interno.ChoferInterno;
        if (!chofer.Activo)
            return Fallo($"El chofer {chofer.NombreCompleto} está inactivo. Cambie el chofer antes de entregar.", ErrorType.Conflict);
        if (chofer.UsuarioId == usuarioId)
            return Fallo(EntregasAChofer.EntregaASiMismo(chofer.NombreCompleto), ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var origen = envio.EstadoEnvioId;
        var cambio = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoAChofer, usuarioId, fecha,
            Normalizar(request.Observaciones) ?? $"Entregado al chofer {chofer.NombreCompleto}.", ct);
        if (cambio.IsFailure) return Fallo(cambio.Error!, cambio.ErrorType);

        var asignacion = await new EntregasAChofer(db).CrearAsync(envio, transporte, chofer, origen, usuarioId, fecha, ct);
        asignacion.TokenSalida = tokenSalida;
        registro.Registrar(envioId, TiposEventoCustodia.EntregaAChofer, usuarioId, fecha,
                choferId: chofer.ChoferInternoId, observaciones: Normalizar(request.Observaciones))
            .Asignacion = asignacion;
        transporte.Interno.FechaEntregaTransportacion = fecha;

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dos entregas simultáneas: el índice único de asignación activa deja pasar una sola.
            return Fallo(YaEntregado, ErrorType.Conflict);
        }

        var equipos = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envioId, ct);
        return Result<EntregaChoferEstadoResponse>.Success(
            Mapear(asignacion, envio.NumeroEnvio, chofer, equipos, await VenceAsync(asignacion, ct)));
    }

    public async Task<Result<SalidaChoferResponse>> EntregarEnSalidaAsync(
        EntregarSalidaRequest request, CancellationToken ct = default)
    {
        static Result<SalidaChoferResponse> Falla(string error, ErrorType tipo) =>
            Result<SalidaChoferResponse>.Failure(error, tipo);

        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Falla("Seleccione los envíos que llevará el chofer.", ErrorType.Validation);
        // Envíos por salida (MAX_ENVIOS_POR_SALIDA, Configuración → Límites de operación): una ruta
        // larga de un día cabe y la lista sigue manejable en el teléfono del chofer.
        var maximo = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.MaxEnviosPorSalida,
            ParametrosSistemaPorOmision.MaxEnviosPorSalida, ct);
        if (ids.Count > maximo)
            return Falla($"Una salida admite hasta {maximo} envíos.", ErrorType.Validation);
        if (usuario.UserId is null)
            return Falla("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var chofer = await db.ChoferesInternos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ChoferInternoId == request.ChoferInternoId, ct);
        if (chofer is null || !chofer.Activo) return Falla("Debe seleccionar un chofer interno activo.", ErrorType.Validation);
        // Desde aquí siempre sale en el transporte de la institución: no se pregunta el tipo.
        var tipoInterno = await TipoInstitucionalAsync(ct);
        if (tipoInterno is null)
            return Falla("No hay un tipo de transporte institucional activo.", ErrorType.Conflict);

        var numeros = await db.Envios.AsNoTracking().Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, x => x.NumeroEnvio, ct);
        var inexistente = ids.FirstOrDefault(id => !numeros.ContainsKey(id));
        if (inexistente != 0) return Falla($"El envío {inexistente} no existe.", ErrorType.NotFound);

        // Todo o nada al asignar: si un envío no se puede entregar, no sale ninguno y el mensaje
        // dice cuál. Se comprueba cada uno antes de tocar ninguno, y además todo va en una
        // transacción por si algo cambia entre la comprobación y el guardado. Después, cada
        // envío sigue su propia suerte (confirmar o rechazar).
        foreach (var id in ids)
        {
            var listo = await PuedeSalirAsync(id, ct);
            if (listo.IsFailure) return Falla($"{numeros[id]}: {listo.Error}", listo.ErrorType);
        }
        var token = Guid.NewGuid();
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                foreach (var id in ids)
                {
                    // Devuelto por un chofer que no lo recibió: el transporte de aquella salida
                    // sigue registrado y se reutiliza con el chofer nuevo. Crear otro chocaría con
                    // el que ya tiene, y el envío quedaría sin poder volver a salir.
                    var existente = await db.Transportes.Include(x => x.Interno)
                        .FirstOrDefaultAsync(x => x.EnvioId == id, ct);
                    if (existente is not null)
                    {
                        var elegido = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId, ct);
                        existente.Interno!.ChoferInterno = elegido;
                        existente.Interno.ChoferInternoId = elegido.ChoferInternoId;
                        existente.Interno.NombreChoferAlMomento = elegido.NombreCompleto;
                        existente.Interno.NumeroEmpleadoAlMomento = elegido.NumeroEmpleado;
                        existente.Interno.FechaEntregaTransportacion = null;
                        await db.SaveChangesAsync(ct);
                    }
                    else
                    {
                        var transporte = await transportes.CrearAsync(new Application.DTOs.Transportes.CrearTransporteRequest
                        {
                            EnvioId = id,
                            TipoTransporteId = tipoInterno.Value,
                            ChoferInternoId = chofer.ChoferInternoId
                        }, ct);
                        if (transporte.IsFailure)
                            throw new OperacionRevertida(Result.Failure($"{numeros[id]}: {transporte.Error}", transporte.ErrorType));
                    }
                    var entrega = await EntregarInternoAsync(id, new EntregarAChoferRequest(), token, ct);
                    if (entrega.IsFailure)
                        throw new OperacionRevertida(Result.Failure($"{numeros[id]}: {entrega.Error}", entrega.ErrorType));
                }
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Falla(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Falla("Uno de los envíos cambió mientras se guardaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        return await ObtenerSalidaAsync(token, ct);
    }

    /// <summary>
    /// Las condiciones de registrar el transporte y entregar al chofer, sin tocar nada. Las mismas
    /// reglas vuelven a aplicarse al guardar (CrearAsync y EntregarInternoAsync).
    /// </summary>
    private async Task<Result> PuedeSalirAsync(int envioId, CancellationToken ct)
    {
        var envio = await db.Envios.AsNoTracking().Include(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.EnvioId == envioId, ct);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return enAlcance;
        if (await db.AsignacionesChofer.AnyAsync(x => x.EnvioId == envioId && x.Activa, ct))
            return Result.Failure("El envío ya está con un chofer.", ErrorType.Conflict);
        // Un transporte ya registrado solo se admite si es el institucional de una salida que no
        // llegó a darse (el chofer la rechazó, o venció o se anuló): se reasigna al chofer nuevo.
        var transporte = await db.Transportes.AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .Select(x => new { x.TipoTransporte.Estrategia, TieneInterno = x.Interno != null, Confirmada = x.Interno != null && x.Interno.EntregaConfirmada })
            .FirstOrDefaultAsync(ct);
        if (transporte is not null
            && (transporte.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional || !transporte.TieneInterno || transporte.Confirmada))
            return Result.Failure("El envío ya tiene transporte registrado.", ErrorType.Conflict);
        if (!ListoParaEntregar(envio))
            return Result.Failure("El envío no está listo para entregarse al chofer.", ErrorType.Conflict);
        if (envio.Direccion == DireccionEnvioEnum.HaciaFilial
            && await alcance.ResolverPerfilAsync(ct) == Application.Interfaces.Security.PerfilAlcance.Filial)
            return Result.Failure("En la vuelta, quien entrega el envío al chofer es Transportación.", ErrorType.Forbidden);
        if (!await db.EnvioEquipos.AnyAsync(x => x.EnvioId == envioId, ct))
            return Result.Failure("No se puede entregar un envío sin equipos.", ErrorType.Conflict);
        return Result.Success();
    }

    public async Task<Result<SalidaChoferResponse>> ObtenerSalidaAsync(Guid tokenSalida, CancellationToken ct = default)
    {
        var asignaciones = await db.AsignacionesChofer.AsNoTracking()
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .Where(x => x.TokenSalida == tokenSalida)
            .OrderBy(x => x.Envio.UbicacionDestino.Nombre).ThenBy(x => x.Envio.NumeroEnvio)
            .ToListAsync(ct);
        if (asignaciones.Count == 0)
            return Result<SalidaChoferResponse>.Failure("La salida no existe.", ErrorType.NotFound);
        var envioIds = asignaciones.Select(x => x.EnvioId).ToList();

        // El alcance de toda la salida en una consulta, no una por envío. Si alguno queda fuera,
        // VerificarAsync sobre ese da el mismo mensaje que antes.
        var visibles = await (await alcance.FiltrarAsync(db.Envios.AsNoTracking(), ct))
            .Where(x => envioIds.Contains(x.EnvioId))
            .Select(x => x.EnvioId)
            .ToListAsync(ct);
        foreach (var id in envioIds.Where(id => !visibles.Contains(id)).Take(1))
        {
            var enAlcance = await alcance.VerificarAsync(id, ct);
            if (enAlcance.IsFailure) return Result<SalidaChoferResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);
        }

        var equipos = await db.EnvioEquipos.AsNoTracking().Where(x => envioIds.Contains(x.EnvioId))
            .GroupBy(x => x.EnvioId).Select(g => new { g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        // El parámetro de vigencia se lee una vez para toda la salida, y solo si alguna fila lo necesita.
        int? minutos = asignaciones.Any(NecesitaMinutos)
            ? await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, ct)
            : null;
        var items = asignaciones.Select(a => new EntregaSalidaItem(
                Mapear(a, a.Envio.NumeroEnvio, a.ChoferInterno, equipos.GetValueOrDefault(a.EnvioId), Vence(a, minutos)),
                a.Envio.UbicacionDestino.Nombre))
            .ToList();
        var chofer = asignaciones[0].ChoferInterno;
        return Result<SalidaChoferResponse>.Success(new SalidaChoferResponse(
            tokenSalida, chofer.ChoferInternoId, chofer.NombreCompleto, chofer.UsuarioId is not null, items));
    }

    /// <summary>
    /// Cuándo vencerá el QR si nadie lo escanea: el vencimiento que se le fijó al crearlo, el mismo
    /// que mira la revisión automática. Una asignación de antes de guardarlo cuenta desde su
    /// entrega con el valor vigente de MIN_VENCIMIENTO_QR_CHOFER.
    /// </summary>
    private async Task<DateTime?> VenceAsync(AsignacionChofer a, CancellationToken ct) =>
        Vence(a, NecesitaMinutos(a)
            ? await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, ct)
            : null);

    /// <summary>Solo la entrega pendiente sin escanear y sin vencimiento guardado lo calcula con el parámetro.</summary>
    private static bool NecesitaMinutos(AsignacionChofer a) =>
        a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Pendiente && a.FechaPrimerEscaneo is null && a.VenceQr is null;

    private static DateTime? Vence(AsignacionChofer a, int? minutos)
    {
        if (!a.Activa || a.Resultado != ResultadoAsignacionChoferEnum.Pendiente || a.FechaPrimerEscaneo is not null)
            return null;
        if (a.VenceQr is DateTime guardado) return guardado;
        return VigenciaCodigo.VenceEn(a.FechaEntrega, minutos ?? VigenciaCodigo.MinutosPorOmision);
    }

    public async Task<Result<EntregaChoferEstadoResponse?>> ObtenerEstadoAsync(int envioId, CancellationToken ct = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return Result<EntregaChoferEstadoResponse?>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var asignacion = await db.AsignacionesChofer.AsNoTracking()
            .Include(x => x.ChoferInterno).Include(x => x.Envio)
            .Where(x => x.EnvioId == envioId)
            // La activa primero: tras un rechazo o vencimiento en un cambio de chofer en ruta, la
            // más reciente es la que no se concretó y el envío lo tiene el chofer anterior.
            .OrderByDescending(x => x.Activa).ThenByDescending(x => x.AsignacionChoferId)
            .FirstOrDefaultAsync(ct);
        if (asignacion is null) return Result<EntregaChoferEstadoResponse?>.Success(null);

        var equipos = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envioId, ct);
        return Result<EntregaChoferEstadoResponse?>.Success(
            Mapear(asignacion, asignacion.Envio.NumeroEnvio, asignacion.ChoferInterno, equipos, await VenceAsync(asignacion, ct)));
    }

    private const string CambioDurante =
        "El envío cambió mientras se guardaba (quizá el chofer acaba de entregarlo). Actualice e intente de nuevo.";

    /// <remarks>
    /// Se guarda en dos pasos dentro de una transacción: la asignación del chofer anterior tiene que
    /// quedar inactiva en la base antes de insertar la del nuevo (índice único de asignación
    /// activa). Cada intento de la estrategia de reintentos parte de cero leyendo la base.
    /// </remarks>
    /// <summary>
    /// Lo que se valida igual para un envío o para varios. Devuelve el motivo normalizado y el código
    /// del tipo. El tipo tiene que ser del tramo y estar activo en el catálogo: los "por equipo"
    /// (faltan, dañados) no describen un problema del viaje.
    /// </summary>
    private async Task<(Result Resultado, string Motivo, string Tipo)> ValidarCambioAsync(
        int choferInternoId, string? tipoPedido, string? motivoPedido, CancellationToken ct)
    {
        if (choferInternoId <= 0) return (Result.Failure("Seleccione el chofer nuevo.", ErrorType.Validation), "", "");
        var tipo = await CatalogoTiposIncidencia.BuscarActivoAsync(db, tipoPedido, AmbitosIncidencia.Tramo, ct);
        if (tipo is null) return (Result.Failure("Seleccione el tipo de incidencia.", ErrorType.Validation), "", "");
        var motivo = Normalizar(motivoPedido);
        if (motivo is null) return (Result.Failure("Indique el motivo del cambio de chofer.", ErrorType.Validation), "", "");
        if (motivo.Length > 1500) return (Result.Failure("El motivo no puede exceder los 1500 caracteres.", ErrorType.Validation), "", "");
        if (usuario.UserId is null)
            return (Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized), "", "");
        return (Result.Success(), motivo, tipo.Codigo);
    }

    private async Task<Result> ValidarChoferNuevoAsync(int choferInternoId, CancellationToken ct)
    {
        var nuevo = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.ChoferInternoId == choferInternoId, ct);
        if (nuevo is null || !nuevo.Activo) return Result.Failure("El chofer seleccionado no existe o está inactivo.", ErrorType.Validation);
        if (nuevo.UsuarioId is null)
            return Result.Failure($"El chofer {nuevo.NombreCompleto} no tiene usuario vinculado: no podría confirmar que recibió los equipos.", ErrorType.Validation);
        if (nuevo.UsuarioId == usuario.UserId)
            return Result.Failure(EntregasAChofer.EntregaASiMismo(nuevo.NombreCompleto), ErrorType.Conflict);
        return Result.Success();
    }

    public async Task<Result<EntregaChoferEstadoResponse>> CambiarChoferEnRutaAsync(
        int envioId, CambiarChoferEnRutaRequest request, CancellationToken ct = default)
    {
        var (valido, motivo, tipo) = await ValidarCambioAsync(request.ChoferInternoId, request.Tipo, request.Motivo, ct);
        if (valido.IsFailure) return Fallo(valido.Error!, valido.ErrorType);
        var usuarioId = usuario.UserId!.Value;
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede cambiar el chofer de un envío en camino.", ct);
        if (permitido.IsFailure) return Fallo(permitido.Error!, permitido.ErrorType);
        var chofer = await ValidarChoferNuevoAsync(request.ChoferInternoId, ct);
        if (chofer.IsFailure) return Fallo(chofer.Error!, chofer.ErrorType);

        Result<EntregaChoferEstadoResponse> resultado = Fallo(CambioDurante, ErrorType.Conflict);
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                resultado = await CambiarEnTransaccionAsync(envioId, request.ChoferInternoId, tipo, motivo, usuarioId, ct);
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Fallo(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (DbUpdateException)
        {
            // Incluye la concurrencia: el chofer entregó o reportó mientras se cambiaba.
            db.ChangeTracker.Clear();
            return Fallo(CambioDurante, ErrorType.Conflict);
        }
        return resultado;
    }

    private async Task<Result<EntregaChoferEstadoResponse>> CambiarEnTransaccionAsync(
        int envioId, int choferNuevoId, string tipo, string motivo, Guid usuarioId, CancellationToken ct)
    {
        var fecha = reloj.GetUtcNow().UtcDateTime;
        var envio = await db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == envioId, ct);
        var codigo = envio.EstadoEnvio.Codigo;
        if (codigo is not (EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.IncidenciaEnTransportacion))
            return Fallo("Solo se puede cambiar el chofer de un envío en tránsito o con incidencia en el camino.", ErrorType.Conflict);
        var anterior = await db.AsignacionesChofer.Include(x => x.ChoferInterno).FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (anterior is null)
            return Fallo("El envío no está a cargo de un chofer interno.", ErrorType.Conflict);
        var nuevo = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == choferNuevoId, ct);
        if (nuevo.ChoferInternoId == anterior.ChoferInternoId)
            return Fallo("El nuevo chofer debe ser distinto del actual.", ErrorType.Validation);
        var transporte = await db.Transportes.SingleAsync(x => x.TransporteId == anterior.TransporteId, ct);
        // Son dos pasos con un guardado en medio: si falta una transición, que se sepa antes de tocar
        // nada, o quedaría el chofer anterior reemplazado y nadie con el envío.
        if ((codigo == EstadoEnvioCodigos.EnTransito
                && !await maquina.EstaConfiguradaAsync(codigo, EstadoEnvioCodigos.IncidenciaEnTransportacion, ct))
            || !await maquina.EstaConfiguradaAsync(EstadoEnvioCodigos.IncidenciaEnTransportacion, EstadoEnvioCodigos.EntregadoAChofer, ct))
            return Fallo("El cambio de chofer en el camino no está configurado (faltan transiciones de estado).", ErrorType.Conflict);

        var deChofer = anterior.ChoferInterno.NombreCompleto;
        // Con un problema ya reportado (por el chofer o por Transportación), el cambio de chofer es
        // su desenlace, no un problema nuevo: se sigue con esa misma incidencia. El motivo del
        // cambio queda en la asignación, en el historial y en el evento de transbordo.
        var incidencia = codigo == EstadoEnvioCodigos.IncidenciaEnTransportacion && anterior.IncidenciaId is int reportada
            ? await db.Incidencias.SingleOrDefaultAsync(x => x.IncidenciaId == reportada, ct)
            : null;
        if (incidencia is null)
        {
            incidencia = new Incidencia
            {
                EnvioId = envioId,
                TransporteId = transporte.TransporteId,
                Tipo = tipo,
                Descripcion = $"Cambio de chofer en ruta: {deChofer} → {nuevo.NombreCompleto}. {motivo}",
                FechaCreacion = fecha,
                UsuarioCreacionId = usuarioId
            };
            db.Incidencias.Add(incidencia);
        }

        if (codigo == EstadoEnvioCodigos.EnTransito)
        {
            var reporte = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.IncidenciaEnTransportacion, usuarioId, fecha,
                $"Incidencia en el camino con el chofer {deChofer}: {motivo}", ct);
            if (reporte.IsFailure) return Fallo(reporte.Error!, reporte.ErrorType);
            registro.Registrar(envioId, TiposEventoCustodia.IncidenciaEnRuta, usuarioId, fecha,
                choferId: anterior.ChoferInternoId, observaciones: motivo).Asignacion = anterior;
        }

        EntregasAChofer.Reemplazar(anterior, fecha, $"Cambio de chofer en ruta: lo recibe {nuevo.NombreCompleto}. {motivo}");
        // Inactiva (el índice admite una sola activa), pero sin fin: sigue respondiendo hasta que
        // el nuevo confirme, y es entonces cuando se le pone FechaFin.
        anterior.FechaFin = null;
        anterior.Incidencia = incidencia;
        await db.SaveChangesAsync(ct);

        var origen = envio.EstadoEnvioId;
        var cambio = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoAChofer, usuarioId, fecha,
            $"Transportación pasó el envío del chofer {deChofer} al chofer {nuevo.NombreCompleto}. Falta que {nuevo.NombreCompleto} confirme los equipos.", ct);
        // Ya hubo un guardado: un fallo aquí tiene que deshacerlo, no confirmarlo a medias.
        if (cambio.IsFailure) throw new OperacionRevertida(Result.Failure(cambio.Error!, cambio.ErrorType));
        var asignacion = await new EntregasAChofer(db).CrearAsync(envio, transporte, nuevo, origen, usuarioId, fecha, ct, anterior.ChoferInternoId);
        asignacion.Incidencia = incidencia;
        registro.Registrar(envioId, TiposEventoCustodia.Transbordo, usuarioId, fecha,
                choferId: nuevo.ChoferInternoId, observaciones: $"De {deChofer} a {nuevo.NombreCompleto}: {motivo}")
            .Asignacion = asignacion;
        await db.SaveChangesAsync(ct);

        var equipos = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envioId, ct);
        return Result<EntregaChoferEstadoResponse>.Success(Mapear(asignacion, envio.NumeroEnvio, nuevo, equipos));
    }

    public async Task<Result<IReadOnlyList<EntregaChoferEstadoResponse>>> CambiarChoferEnLoteAsync(
        CambiarChoferEnLoteRequest request, CancellationToken ct = default)
    {
        static Result<IReadOnlyList<EntregaChoferEstadoResponse>> Falla(string error, ErrorType tipo) =>
            Result<IReadOnlyList<EntregaChoferEstadoResponse>>.Failure(error, tipo);

        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Falla("Seleccione los envíos a los que cambiará el chofer.", ErrorType.Validation);
        if (ids.Count > 50) return Falla("Se pueden cambiar hasta 50 envíos a la vez.", ErrorType.Validation);
        var (valido, motivo, tipo) = await ValidarCambioAsync(request.ChoferInternoId, request.Tipo, request.Motivo, ct);
        if (valido.IsFailure) return Falla(valido.Error!, valido.ErrorType);
        var usuarioId = usuario.UserId!.Value;
        foreach (var id in ids)
        {
            var permitido = await SoloTransportacionAsync(id, "Solo Transportación puede cambiar el chofer de un envío en camino.", ct);
            if (permitido.IsFailure) return Falla(permitido.Error!, permitido.ErrorType);
        }
        var chofer = await ValidarChoferNuevoAsync(request.ChoferInternoId, ct);
        if (chofer.IsFailure) return Falla(chofer.Error!, chofer.ErrorType);

        // Todo o nada. Se comprueba cada envío antes de tocar ninguno, y además todo va en una
        // transacción por si algo cambia entre la comprobación y el guardado.
        var numeros = await db.Envios.AsNoTracking().Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, x => x.NumeroEnvio, ct);
        foreach (var id in ids)
        {
            var listo = await PuedeCambiarAsync(id, request.ChoferInternoId, ct);
            if (listo.IsFailure) return Falla($"{numeros[id]}: {listo.Error}", listo.ErrorType);
        }

        var hechos = new List<EntregaChoferEstadoResponse>();
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                hechos.Clear();
                foreach (var id in ids)
                {
                    var uno = await CambiarEnTransaccionAsync(id, request.ChoferInternoId, tipo, motivo, usuarioId, ct);
                    if (uno.IsFailure)
                        throw new OperacionRevertida(Result.Failure($"{numeros[id]}: {uno.Error}", uno.ErrorType));
                    hechos.Add(uno.Value!);
                }
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Falla(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Falla(CambioDurante, ErrorType.Conflict);
        }
        return Result<IReadOnlyList<EntregaChoferEstadoResponse>>.Success(hechos);
    }

    /// <summary>Las condiciones de CambiarEnTransaccionAsync, sin tocar nada.</summary>
    private async Task<Result> PuedeCambiarAsync(int envioId, int choferNuevoId, CancellationToken ct)
    {
        var codigo = await db.Envios.AsNoTracking().Where(x => x.EnvioId == envioId).Select(x => x.EstadoEnvio.Codigo).SingleAsync(ct);
        if (codigo is not (EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.IncidenciaEnTransportacion))
            return Result.Failure("Solo se puede cambiar el chofer de un envío en tránsito o con incidencia en el camino.", ErrorType.Conflict);
        var anterior = await db.AsignacionesChofer.AsNoTracking().FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (anterior is null) return Result.Failure("El envío no está a cargo de un chofer interno.", ErrorType.Conflict);
        if (anterior.ChoferInternoId == choferNuevoId)
            return Result.Failure("El nuevo chofer debe ser distinto del actual.", ErrorType.Validation);
        return Result.Success();
    }

    public async Task<Result> ReportarIncidenciaEnRutaAsync(int envioId, ReportarIncidenciaRequest request, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede registrar una incidencia en el camino.", ct);
        if (permitido.IsFailure) return permitido;

        var envio = await db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == envioId, ct);
        var activa = await db.AsignacionesChofer.Include(x => x.ChoferInterno).FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (activa is null) return Result.Failure("El envío no está a cargo de un chofer interno.", ErrorType.Conflict);

        var reportado = await IncidenciaEnRuta.ReportarAsync(db, maquina, registro, envio, activa, request,
            usuarioId, reloj.GetUtcNow().UtcDateTime, null, "Transportación", ct);
        return reportado.IsFailure ? reportado : await GuardarAsync(ct);
    }

    public async Task<Result<IReadOnlyList<EnvioEnRutaResponse>>> ListarEnRutaAsync(CancellationToken ct = default)
    {
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.Transportacion or PerfilAlcance.Tecnologia or PerfilAlcance.Global))
            return Result<IReadOnlyList<EnvioEnRutaResponse>>.Failure("Solo Transportación ve los envíos en ruta.", ErrorType.Forbidden);

        var envios = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), ct);
        var filas = await envios
            .Where(x => ((x.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransito || x.EstadoEnvio.Codigo == EstadoEnvioCodigos.IncidenciaEnTransportacion)
                    && x.AsignacionesChofer.Any(a => a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Confirmada))
                || (x.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer
                    && x.AsignacionesChofer.Any(a => a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                        && a.EntregadoPorChoferInternoId != null)))
            .Select(x => new
            {
                x.EnvioId, x.NumeroEnvio, x.Direccion,
                Origen = x.UbicacionOrigen.Nombre, Destino = x.UbicacionDestino.Nombre, Estado = x.EstadoEnvio.Codigo,
                Activa = x.AsignacionesChofer.Where(a => a.Activa).Select(a => new
                {
                    a.Resultado, a.ChoferInternoId, Chofer = a.ChoferInterno.NombreCompleto, a.FechaConfirmacion, a.TokenQr,
                    a.EntregadoPorChoferInternoId, Anterior = a.EntregadoPorChofer != null ? a.EntregadoPorChofer.NombreCompleto : null
                }).First(),
                // En un cambio en curso, el anterior lo tiene desde que él confirmó. Solo cuentan
                // los tramos confirmados: si el cambio se volvió a cambiar, el pendiente que se
                // reemplazó nunca tuvo el envío (y no tiene fecha de confirmación).
                DesdeAnterior = x.AsignacionesChofer
                    .Where(a => !a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Reemplazada && a.FechaConfirmacion != null)
                    .OrderByDescending(a => a.AsignacionChoferId).Select(a => a.FechaConfirmacion).FirstOrDefault(),
                Incidencia = x.Incidencias.Where(i => i.EnvioEquipoId == null)
                    .OrderByDescending(i => i.FechaCreacion).ThenByDescending(i => i.IncidenciaId)
                    .Select(i => new { i.Tipo, i.Descripcion, i.FechaCreacion }).FirstOrDefault()
            })
            .ToListAsync(ct);
        // Semáforo del tiempo objetivo por etapa (diseño §5): una sola consulta para todas las tarjetas.
        var medidas = await semaforos.MedirAsync(filas.Select(x => x.EnvioId), ct);

        var lista = filas
            .Select(x =>
            {
                var medida = medidas.GetValueOrDefault(x.EnvioId);
                var enCambio = x.Activa.Resultado == ResultadoAsignacionChoferEnum.Pendiente;
                return new EnvioEnRutaResponse(x.EnvioId, x.NumeroEnvio, x.Direccion, x.Origen, x.Destino, x.Estado,
                    enCambio ? x.Activa.EntregadoPorChoferInternoId!.Value : x.Activa.ChoferInternoId,
                    enCambio ? x.Activa.Anterior! : x.Activa.Chofer,
                    enCambio ? x.DesdeAnterior : x.Activa.FechaConfirmacion,
                    enCambio ? x.Activa.Chofer : null,
                    enCambio ? x.Activa.TokenQr : null,
                    x.Incidencia?.Tipo, x.Incidencia?.Descripcion, x.Incidencia?.FechaCreacion,
                    medida?.Semaforo, medida?.Horas);
            })
            // Lo que pide decisión primero: con incidencia, luego cambios en curso, luego el resto.
            .OrderBy(x => x.EstadoCodigo == EstadoEnvioCodigos.IncidenciaEnTransportacion ? 0 : x.ChoferEnEspera is not null ? 1 : 2)
            .ThenBy(x => x.Desde)
            .ToList();
        return Result<IReadOnlyList<EnvioEnRutaResponse>>.Success(lista);
    }

    public async Task<Result> ContinuarEnRutaAsync(int envioId, ContinuarEnRutaRequest request, CancellationToken ct = default)
    {
        var motivo = Normalizar(request.Motivo);
        if (motivo is null) return Result.Failure("Indique cómo se resolvió la incidencia.", ErrorType.Validation);
        if (motivo.Length > 2000) return Result.Failure("El motivo no puede exceder los 2000 caracteres.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede resolver una incidencia en el camino.", ct);
        if (permitido.IsFailure) return permitido;

        var envio = await db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == envioId, ct);
        var actual = await db.AsignacionesChofer.Include(x => x.ChoferInterno).FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.IncidenciaEnTransportacion || actual is null)
            return Result.Failure("El envío no tiene una incidencia en el camino pendiente.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var sigue = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EnTransito, usuarioId, fecha,
            $"Sigue en tránsito con el chofer {actual.ChoferInterno.NombreCompleto}: {motivo}", ct);
        if (sigue.IsFailure) return sigue;
        // Sin evento, el monitor no mostraba quién resolvió la incidencia ni cuándo.
        registro.Registrar(envioId, TiposEventoCustodia.ContinuaEnRuta, usuarioId, fecha, actual.AsignacionChoferId,
            actual.ChoferInternoId, observaciones: motivo);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(CambioDurante, ErrorType.Conflict);
        }
    }

    private const string SinEntregaPendiente = "El envío no tiene una entrega al chofer pendiente de confirmar.";

    public async Task<Result> DeclararRetiroAsync(int envioId, MotivoRequest request, CancellationToken ct = default)
    {
        var motivo = ValidarMotivo(request.Motivo, out var invalido);
        if (motivo is null) return invalido!;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (!await db.Envios.AnyAsync(x => x.EnvioId == envioId, ct)) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return enAlcance;

        var asignacion = await PendienteAsync(envioId, ct);
        if (asignacion is null) return Result.Failure(SinEntregaPendiente, ErrorType.Conflict);
        // Declara quien entregó, porque da fe de lo que vio: la filial en la ida; Transportación en
        // la vuelta y en un cambio de chofer en ruta. Nadie más: quien no estuvo ahí usa la
        // confirmación manual, que deja la atribución correcta.
        var perfil = await alcance.ResolverPerfilAsync(ct);
        var entregoLaFilial = asignacion.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
            && asignacion.EntregadoPorChoferInternoId is null;
        if (perfil != (entregoLaFilial ? PerfilAlcance.Filial : PerfilAlcance.Transportacion))
            return Result.Failure(
                "Solo quien entregó el envío puede declarar que el chofer se lo llevó. Si no estuvo presente, use «Confirmar en nombre del chofer».",
                ErrorType.Forbidden);
        if (!asignacion.ChoferInterno.Activo)
            return Result.Failure($"El chofer {asignacion.ChoferInterno.NombreCompleto} está inactivo.", ErrorType.Conflict);
        if (asignacion.FechaPrimerEscaneo is null)
            return Result.Failure("No hay registro de que el chofer escaneara el QR; escala el caso a Transportación.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var confirmada = await EntregasAChofer.AplicarConfirmacionAsync(db, maquina, asignacion, TipoConfirmacionChoferEnum.Declarada,
            $"Quien entregó declara que el chofer {asignacion.ChoferInterno.NombreCompleto} se llevó el envío sin confirmar: {motivo}",
            usuarioId, fecha, ct);
        if (confirmada.IsFailure) return confirmada;
        asignacion.Motivo = motivo;
        registro.Registrar(envioId, TiposEventoCustodia.RetiroDeclarado, usuarioId, fecha, asignacion.AsignacionChoferId,
            asignacion.ChoferInternoId, observaciones: motivo);
        return await GuardarAsync(ct);
    }

    public async Task<Result> ConfirmarManualAsync(int envioId, MotivoRequest request, CancellationToken ct = default)
    {
        var motivo = ValidarMotivo(request.Motivo, out var invalido);
        if (motivo is null) return invalido!;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede confirmar en nombre del chofer.", ct);
        if (permitido.IsFailure) return permitido;

        var asignacion = await PendienteAsync(envioId, ct);
        if (asignacion is null) return Result.Failure(SinEntregaPendiente, ErrorType.Conflict);
        if (!asignacion.ChoferInterno.Activo)
            return Result.Failure($"El chofer {asignacion.ChoferInterno.NombreCompleto} está inactivo.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var confirmada = await EntregasAChofer.AplicarConfirmacionAsync(db, maquina, asignacion, TipoConfirmacionChoferEnum.Manual,
            $"Transportación confirmó en nombre del chofer {asignacion.ChoferInterno.NombreCompleto}: {motivo}",
            usuarioId, fecha, ct);
        if (confirmada.IsFailure) return confirmada;
        asignacion.Motivo = motivo;
        registro.Registrar(envioId, TiposEventoCustodia.ConfirmacionManual, usuarioId, fecha, asignacion.AsignacionChoferId,
            asignacion.ChoferInternoId, observaciones: motivo);
        return await GuardarAsync(ct);
    }

    public async Task<Result> AnularEntregaPendienteAsync(int envioId, MotivoRequest request, CancellationToken ct = default)
    {
        var motivo = ValidarMotivo(request.Motivo, out var invalido);
        if (motivo is null) return invalido!;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede anular una entrega al chofer.", ct);
        if (permitido.IsFailure) return permitido;

        try
        {
            // Dos guardados en una transacción en un cambio en ruta: la entrega anulada tiene que
            // quedar inactiva antes de reactivar la del chofer anterior (índice de asignación activa).
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                var a = await PendienteAsync(envioId, ct)
                    ?? throw new OperacionRevertida(Result.Failure(SinEntregaPendiente, ErrorType.Conflict));
                var fecha = reloj.GetUtcNow().UtcDateTime;
                var origen = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == a.EstadoOrigenId, ct);
                var vuelta = await maquina.AplicarAsync(a.Envio, origen.Codigo, usuarioId, fecha,
                    $"Transportación anuló la entrega al chofer {a.ChoferInterno.NombreCompleto}: {motivo}", ct);
                if (vuelta.IsFailure) throw new OperacionRevertida(vuelta);
                a.Resultado = ResultadoAsignacionChoferEnum.Rechazada;
                a.Activa = false;
                a.FechaFin = fecha;
                a.Motivo = $"Anulada por Transportación: {motivo}";
                registro.Registrar(envioId, TiposEventoCustodia.AnulacionEntrega, usuarioId, fecha, a.AsignacionChoferId,
                    a.ChoferInternoId, observaciones: motivo);
                await db.SaveChangesAsync(ct);

                if (a.EntregadoPorChoferInternoId is int anterior)
                {
                    await EntregasAChofer.ReactivarAnteriorAsync(db, envioId, anterior, ct);
                    await db.SaveChangesAsync(ct);
                }
            }, ct);
            return Result.Success();
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return revertida.Resultado;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure("La entrega cambió mientras se guardaba (quizá el chofer acaba de confirmar). Actualice e intente de nuevo.", ErrorType.Conflict);
        }
    }

    public async Task<Result> DeshacerEntregaEnFilialAsync(int envioId, MotivoRequest request, CancellationToken ct = default)
    {
        var motivo = ValidarMotivo(request.Motivo, out var invalido);
        if (motivo is null) return invalido!;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede deshacer una entrega en filial.", ct);
        if (permitido.IsFailure) return permitido;

        var a = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (a is null || a.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.PendienteRecepcionFilial)
            return Result.Failure("El envío no está esperando la recepción de la filial.", ErrorType.Conflict);
        // Si la filial ya empezó a verificar equipos, los tiene delante: no fue un error.
        if (await db.RecepcionEquipos.AnyAsync(x => x.Recepcion.EnvioId == envioId, ct))
            return Result.Failure("La filial ya empezó a recibir este envío; no se puede deshacer la entrega.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var chofer = a.ChoferInterno.NombreCompleto;
        var vuelta = await maquina.AplicarAsync(a.Envio, EstadoEnvioCodigos.EnTransito, usuarioId, fecha,
            $"Transportación deshizo la entrega en filial marcada por el chofer {chofer}; sigue en camino con él: {motivo}", ct);
        if (vuelta.IsFailure) return vuelta;
        a.FechaEntregaDestino = null;
        a.FechaAlertaRecepcion = null;
        // El QR y el código de esa entrega ya no sirven: la filial no tiene nada que confirmar.
        a.TokenEntregaSede = null;
        a.CodigoEntregaSede = null;
        a.FechaCodigoEntregaSede = null;
        a.VenceCodigoEntregaSede = null;
        RecepcionSedeService.BorrarToma(a);
        registro.Registrar(envioId, TiposEventoCustodia.EntregaDeshecha, usuarioId, fecha, a.AsignacionChoferId,
            a.ChoferInternoId, observaciones: motivo);
        return await GuardarAsync(ct);
    }

    public async Task<Result<IReadOnlyList<AlertaCustodiaResponse>>> ListarAlertasAbiertasAsync(CancellationToken ct = default)
    {
        var envios = (await alcance.FiltrarAsync(db.Envios.AsNoTracking(), ct)).Select(x => x.EnvioId);
        var filas = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && envios.Contains(x.EnvioId)
                && ((x.Resultado == ResultadoAsignacionChoferEnum.Pendiente && x.FechaAlertaEscaneo != null)
                    || (x.Resultado == ResultadoAsignacionChoferEnum.Confirmada && x.FechaAlertaRecepcion != null
                        && (x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial
                            || x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion))))
            .Select(x => new
            {
                x.EnvioId, x.Envio.NumeroEnvio, x.Resultado, Chofer = x.ChoferInterno.NombreCompleto,
                x.FechaPrimerEscaneo, x.FechaEntregaDestino, Filial = x.Envio.UbicacionDestino.Nombre,
                Estado = x.Envio.EstadoEnvio.Codigo
            })
            .ToListAsync(ct);

        // Tres alertas: el chofer escaneó y no confirma, la filial no verifica lo que el chofer le
        // dejó, o Transportación no confirma lo que el chofer dejó en la sede.
        var alertas = filas
            .Select(x => x.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                ? new AlertaCustodiaResponse(x.EnvioId, x.NumeroEnvio, "ESCANEO_SIN_CONFIRMAR", x.Chofer, x.FechaPrimerEscaneo!.Value,
                    $"El chofer {x.Chofer} escaneó el QR de {x.NumeroEnvio} y no ha confirmado los equipos.")
                : x.Estado == EstadoEnvioCodigos.PendienteRecepcionTransportacion
                    ? new AlertaCustodiaResponse(x.EnvioId, x.NumeroEnvio, AvisosDeCustodia.TipoSedeSinConfirmar, x.Chofer,
                        x.FechaEntregaDestino!.Value,
                        $"El chofer {x.Chofer} entregó {x.NumeroEnvio} en la sede y Transportación no lo ha confirmado.")
                    : new AlertaCustodiaResponse(x.EnvioId, x.NumeroEnvio, "RECEPCION_PENDIENTE", x.Chofer, x.FechaEntregaDestino!.Value,
                        $"El chofer {x.Chofer} entregó {x.NumeroEnvio} en {x.Filial} y la filial no ha verificado los equipos."))
            .OrderBy(x => x.Desde)
            .ToList();
        return Result<IReadOnlyList<AlertaCustodiaResponse>>.Success(alertas);
    }

    /// <summary>La entrega activa que espera al chofer, con lo necesario para confirmarla.</summary>
    private async Task<AsignacionChofer?> PendienteAsync(int envioId, CancellationToken ct)
    {
        var a = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId && x.Activa, ct);
        return a is { Resultado: ResultadoAsignacionChoferEnum.Pendiente }
            && a.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer ? a : null;
    }

    private static string? ValidarMotivo(string? valor, out Result? invalido)
    {
        var motivo = Normalizar(valor);
        invalido = motivo is null ? Result.Failure("Indique el motivo.", ErrorType.Validation)
            : motivo.Length > 2000 ? Result.Failure("El motivo no puede exceder los 2000 caracteres.", ErrorType.Validation)
            : null;
        return invalido is null ? motivo : null;
    }

    private async Task<Result> GuardarAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // El chofer confirmó o rechazó, o el QR venció, mientras tanto.
            return Result.Failure(CambioDurante, ErrorType.Conflict);
        }
    }

    /// <summary>
    /// El chofer reporta, pero decide Transportación: ni la filial ni el propio chofer pasan un
    /// envío en camino a otro chofer.
    /// </summary>
    private async Task<Result> SoloTransportacionAsync(int envioId, string mensaje, CancellationToken ct)
    {
        if (!await db.Envios.AnyAsync(x => x.EnvioId == envioId, ct)) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.Transportacion or PerfilAlcance.Tecnologia or PerfilAlcance.Global))
            return Result.Failure(mensaje, ErrorType.Forbidden);
        return await alcance.VerificarAsync(envioId, ct);
    }

    /// <summary>La filial entrega en la ida; Transportación, en la vuelta.</summary>
    private static bool ListoParaEntregar(Envio envio) =>
        (envio.Direccion == DireccionEnvioEnum.HaciaTecnologia && envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnFilial)
        || (envio.Direccion == DireccionEnvioEnum.HaciaFilial && envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransportacion);

    internal static EntregaChoferEstadoResponse Mapear(
        AsignacionChofer a, string numeroEnvio, ChoferInterno chofer, int equipos, DateTime? vence = null) =>
        new(a.AsignacionChoferId, a.EnvioId, numeroEnvio, chofer.ChoferInternoId, chofer.NombreCompleto,
            chofer.UsuarioId is not null, a.TokenQr, a.Resultado, a.FechaEntrega, a.FechaPrimerEscaneo,
            a.FechaConfirmacion, equipos, a.Motivo, a.FechaFin, a.EntregadoPorChoferInternoId, a.TipoConfirmacion, vence);

    private static Result<EntregaChoferEstadoResponse> Fallo(string error, ErrorType tipo) =>
        Result<EntregaChoferEstadoResponse>.Failure(error, tipo);

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
