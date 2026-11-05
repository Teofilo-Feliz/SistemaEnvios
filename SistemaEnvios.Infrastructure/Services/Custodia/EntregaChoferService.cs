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

namespace SistemaEnvios.Infrastructure.Services.Custodia;

public sealed class EntregaChoferService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj) : IEntregaChoferService
{
    private const string YaEntregado = "El envío ya fue entregado al chofer; esperando su confirmación.";

    public async Task<Result<EntregaChoferEstadoResponse>> EntregarAsync(
        int envioId, EntregarAChoferRequest request, CancellationToken ct = default)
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

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var origen = envio.EstadoEnvioId;
        var cambio = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoAChofer, usuarioId, fecha,
            Normalizar(request.Observaciones) ?? $"Entregado al chofer {chofer.NombreCompleto}.", ct);
        if (cambio.IsFailure) return Fallo(cambio.Error!, cambio.ErrorType);

        var asignacion = new EntregasAChofer(db).Crear(envio, transporte, chofer, origen, usuarioId, fecha);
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
        return Result<EntregaChoferEstadoResponse>.Success(Mapear(asignacion, envio.NumeroEnvio, chofer, equipos));
    }

    public async Task<Result<EntregaChoferEstadoResponse?>> ObtenerEstadoAsync(int envioId, CancellationToken ct = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, ct);
        if (enAlcance.IsFailure) return Result<EntregaChoferEstadoResponse?>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var asignacion = await db.AsignacionesChofer.AsNoTracking()
            .Include(x => x.ChoferInterno).Include(x => x.Envio)
            .Where(x => x.EnvioId == envioId)
            .OrderByDescending(x => x.AsignacionChoferId)
            .FirstOrDefaultAsync(ct);
        if (asignacion is null) return Result<EntregaChoferEstadoResponse?>.Success(null);

        var equipos = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envioId, ct);
        return Result<EntregaChoferEstadoResponse?>.Success(
            Mapear(asignacion, asignacion.Envio.NumeroEnvio, asignacion.ChoferInterno, equipos));
    }

    /// <summary>Tipos que admite un cambio de chofer en ruta: faltante y daño son por equipo, no del tramo.</summary>
    private static readonly string[] TiposCambioEnRuta =
        [TiposIncidencia.Averia, TiposIncidencia.Accidente, TiposIncidencia.Salud, TiposIncidencia.Otro];

    private const string CambioDurante =
        "El envío cambió mientras se guardaba (quizá el chofer acaba de entregarlo). Actualice e intente de nuevo.";

    /// <remarks>
    /// Se guarda en dos pasos dentro de una transacción: la asignación del chofer anterior tiene que
    /// quedar inactiva en la base antes de insertar la del nuevo (índice único de asignación
    /// activa). Cada intento de la estrategia de reintentos parte de cero leyendo la base.
    /// </remarks>
    public async Task<Result<EntregaChoferEstadoResponse>> CambiarChoferEnRutaAsync(
        int envioId, CambiarChoferEnRutaRequest request, CancellationToken ct = default)
    {
        if (request.ChoferInternoId <= 0) return Fallo("Seleccione el chofer nuevo.", ErrorType.Validation);
        if (!TiposCambioEnRuta.Contains(request.Tipo)) return Fallo("Seleccione el tipo de incidencia.", ErrorType.Validation);
        var motivo = Normalizar(request.Motivo);
        if (motivo is null) return Fallo("Indique el motivo del cambio de chofer.", ErrorType.Validation);
        if (motivo.Length > 1500) return Fallo("El motivo no puede exceder los 1500 caracteres.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var permitido = await SoloTransportacionAsync(envioId, "Solo Transportación puede cambiar el chofer de un envío en camino.", ct);
        if (permitido.IsFailure) return Fallo(permitido.Error!, permitido.ErrorType);

        var nuevo = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.ChoferInternoId == request.ChoferInternoId, ct);
        if (nuevo is null || !nuevo.Activo) return Fallo("El chofer seleccionado no existe o está inactivo.", ErrorType.Validation);
        if (nuevo.UsuarioId is null)
            return Fallo($"El chofer {nuevo.NombreCompleto} no tiene usuario vinculado: no podría confirmar que recibió los equipos.", ErrorType.Validation);

        Result<EntregaChoferEstadoResponse> resultado = Fallo(CambioDurante, ErrorType.Conflict);
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                resultado = await CambiarEnTransaccionAsync(envioId, request.ChoferInternoId, request.Tipo, motivo, usuarioId, ct);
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
        var incidencia = new Incidencia
        {
            EnvioId = envioId,
            TransporteId = transporte.TransporteId,
            Tipo = tipo,
            Descripcion = $"Cambio de chofer en ruta: {deChofer} → {nuevo.NombreCompleto}. {motivo}",
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
        db.Incidencias.Add(incidencia);

        if (codigo == EstadoEnvioCodigos.EnTransito)
        {
            var reporte = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.IncidenciaEnTransportacion, usuarioId, fecha,
                $"Incidencia en el camino con el chofer {deChofer}: {motivo}", ct);
            if (reporte.IsFailure) return Fallo(reporte.Error!, reporte.ErrorType);
            registro.Registrar(envioId, TiposEventoCustodia.IncidenciaEnRuta, usuarioId, fecha,
                choferId: anterior.ChoferInternoId, observaciones: motivo).Asignacion = anterior;
        }

        EntregasAChofer.Reemplazar(anterior, fecha, $"Cambio de chofer en ruta: lo recibe {nuevo.NombreCompleto}. {motivo}");
        anterior.Incidencia = incidencia;
        await db.SaveChangesAsync(ct);

        var origen = envio.EstadoEnvioId;
        var cambio = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoAChofer, usuarioId, fecha,
            $"Transportación pasó el envío del chofer {deChofer} al chofer {nuevo.NombreCompleto}. Falta que {nuevo.NombreCompleto} confirme los equipos.", ct);
        // Ya hubo un guardado: un fallo aquí tiene que deshacerlo, no confirmarlo a medias.
        if (cambio.IsFailure) throw new OperacionRevertida(Result.Failure(cambio.Error!, cambio.ErrorType));
        var asignacion = new EntregasAChofer(db).Crear(envio, transporte, nuevo, origen, usuarioId, fecha, anterior.ChoferInternoId);
        asignacion.Incidencia = incidencia;
        registro.Registrar(envioId, TiposEventoCustodia.Transbordo, usuarioId, fecha,
                choferId: nuevo.ChoferInternoId, observaciones: $"De {deChofer} a {nuevo.NombreCompleto}: {motivo}")
            .Asignacion = asignacion;
        await db.SaveChangesAsync(ct);

        var equipos = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envioId, ct);
        return Result<EntregaChoferEstadoResponse>.Success(Mapear(asignacion, envio.NumeroEnvio, nuevo, equipos));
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

    internal static EntregaChoferEstadoResponse Mapear(AsignacionChofer a, string numeroEnvio, ChoferInterno chofer, int equipos) =>
        new(a.AsignacionChoferId, a.EnvioId, numeroEnvio, chofer.ChoferInternoId, chofer.NombreCompleto,
            chofer.UsuarioId is not null, a.TokenQr, a.Resultado, a.FechaEntrega, a.FechaPrimerEscaneo,
            a.FechaConfirmacion, equipos, a.Motivo, a.FechaFin, a.EntregadoPorChoferInternoId);

    private static Result<EntregaChoferEstadoResponse> Fallo(string error, ErrorType tipo) =>
        Result<EntregaChoferEstadoResponse>.Failure(error, tipo);

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
