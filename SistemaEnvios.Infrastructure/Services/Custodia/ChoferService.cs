using FluentValidation;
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

public sealed class ChoferService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    IValidator<ConfirmarEntregaRequest> validarConfirmacion,
    IValidator<RechazarEntregaRequest> validarRechazo) : IChoferService
{
    private const string NoEsTuya = "La entrega no existe o no está asignada a ti.";
    private const string YaProcesada = "La entrega ya fue procesada.";
    private const string Reasignada = "Esta entrega fue reasignada a otro chofer.";
    private const string ClaveTransportacion = "TRANSPORTACION";

    public async Task<Result<MisEnviosResponse>> ListarMisEnviosAsync(CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<MisEnviosResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        await RegistrarUsuarioChoferAsync(usuarioId, ct);
        var chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Activo, ct);
        if (chofer is null) return Result<MisEnviosResponse>.Success(new MisEnviosResponse(false, [], []));

        var asignaciones = await db.AsignacionesChofer.AsNoTracking()
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionOrigen)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Where(x => x.ChoferInternoId == chofer.ChoferInternoId && x.Activa)
            .OrderBy(x => x.FechaEntrega)
            .ToListAsync(ct);
        var envioIds = asignaciones.Select(x => x.EnvioId).ToList();
        var equipos = await db.EnvioEquipos.AsNoTracking()
            .Where(x => envioIds.Contains(x.EnvioId))
            .GroupBy(x => x.EnvioId)
            .Select(g => new { EnvioId = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.EnvioId, x => x.Total, ct);
        int Equipos(int envioId) => equipos.GetValueOrDefault(envioId);

        var porConfirmar = asignaciones
            .Where(x => x.Resultado == ResultadoAsignacionChoferEnum.Pendiente)
            .Select(x => new EntregaPendienteChofer(x.TokenQr, x.EnvioId, x.Envio.NumeroEnvio,
                x.Envio.UbicacionOrigen.Nombre, Equipos(x.EnvioId), x.FechaEntrega, x.FechaPrimerEscaneo))
            .ToList();

        // Lo que va hacia Tecnología se entrega en Transportación, todo junto. Lo que va a filiales,
        // en cada filial: un grupo por destino.
        var grupos = asignaciones
            .Where(x => x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .GroupBy(x => x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                ? (Clave: ClaveTransportacion, Destino: "Transportación", Lote: true)
                : (Clave: $"UBICACION-{x.Envio.UbicacionDestinoId}", Destino: x.Envio.UbicacionDestino.Nombre, Lote: false))
            .OrderBy(g => g.Key.Lote ? 0 : 1).ThenBy(g => g.Key.Destino)
            .Select(g => new GrupoDestinoChofer(g.Key.Clave, g.Key.Destino, g.Key.Lote, g
                .Select(x => new EnvioChoferItem(x.EnvioId, x.Envio.NumeroEnvio, x.Envio.UbicacionOrigen.Nombre,
                    x.Envio.UbicacionDestino.Nombre, Equipos(x.EnvioId), x.Envio.EstadoEnvio.Codigo))
                .ToList()))
            .ToList();

        return Result<MisEnviosResponse>.Success(new MisEnviosResponse(true, porConfirmar, grupos));
    }

    /// <summary>República Dominicana no tiene horario de verano: siempre UTC−4.</summary>
    private static readonly TimeSpan DesfaseRepublicaDominicana = TimeSpan.FromHours(-4);

    public async Task<Result<IReadOnlyList<EntregaCerradaChofer>>> ListarHistorialAsync(DateOnly? fecha, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<IReadOnlyList<EntregaCerradaChofer>>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId, ct);
        if (chofer is null) return Result<IReadOnlyList<EntregaCerradaChofer>>.Success([]);

        // El día se cuenta en hora local, no en UTC: lo que el chofer hizo a las 9 p. m. es de hoy.
        var dia = fecha ?? DateOnly.FromDateTime(Ahora().Add(DesfaseRepublicaDominicana));
        var desde = dia.ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;
        var hasta = desde.AddDays(1);

        var historial = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.ChoferInternoId == chofer.ChoferInternoId && !x.Activa
                // Una entrega en filial cuenta el día en que el chofer la dejó, no el día en que la filial
                // la verificó: es lo que el chofer hizo.
                && (x.FechaEntregaDestino ?? x.FechaFin) >= desde && (x.FechaEntregaDestino ?? x.FechaFin) < hasta)
            .OrderByDescending(x => x.FechaEntregaDestino ?? x.FechaFin)
            .Select(x => new EntregaCerradaChofer(x.EnvioId, x.Envio.NumeroEnvio, x.Envio.UbicacionOrigen.Nombre,
                x.Envio.UbicacionDestino.Nombre, x.Resultado, (x.FechaEntregaDestino ?? x.FechaFin)!.Value, x.Motivo))
            .ToListAsync(ct);
        return Result<IReadOnlyList<EntregaCerradaChofer>>.Success(historial);
    }

    public async Task<Result<EntregaParaChoferResponse>> AbrirEntregaAsync(
        Guid token, DatosDispositivo dispositivo, bool escaneado = true, CancellationToken ct = default)
    {
        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return Result<EntregaParaChoferResponse>.Failure(error!.Error!, error.ErrorType);

        // Solo leer el QR cuenta como escaneo: es lo que prueba que el chofer estuvo frente a
        // quien entrega, y de eso dependen la alerta de 15 minutos y el retiro declarado.
        // Y solo mientras la entrega espera al chofer: reabrir una ya confirmada o rechazada no es
        // escanear nada, y contarlo ensuciaría el monitor de custodia.
        if (escaneado && asignacion.Activa && asignacion.Resultado == ResultadoAsignacionChoferEnum.Pendiente)
        {
            var fecha = Ahora();
            asignacion.FechaPrimerEscaneo ??= fecha;
            registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Escaneo, usuario.UserId, fecha,
                asignacion.AsignacionChoferId, asignacion.ChoferInternoId, dispositivo);
            await unitOfWork.SaveChangesAsync(ct);
        }

        var equipos = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EnvioId == asignacion.EnvioId)
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new EquipoParaVerificar(x.EnvioEquipoId, x.Equipo.CodigoActivo, x.Equipo.NumeroSerie,
                x.Equipo.TipoEquipo.Nombre, x.Equipo.Marca, x.Equipo.Modelo))
            .ToListAsync(ct);
        var envio = asignacion.Envio;
        return Result<EntregaParaChoferResponse>.Success(new EntregaParaChoferResponse(
            asignacion.TokenQr, envio.EnvioId, envio.NumeroEnvio, envio.UbicacionOrigen.Nombre,
            envio.UbicacionDestino.Nombre, asignacion.Resultado, equipos));
    }

    public async Task<Result> ConfirmarEntregaAsync(
        Guid token, ConfirmarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var validacion = await validarConfirmacion.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Result.Failure(validacion.ToErrorMessage(), ErrorType.Validation);

        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return error!;
        var pendiente = VerificarPendiente(asignacion);
        if (pendiente.IsFailure) return pendiente;

        var delEnvio = await db.EnvioEquipos.Where(x => x.EnvioId == asignacion.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync(ct);
        if (!delEnvio.ToHashSet().SetEquals(request.EnvioEquipoIds))
            return Result.Failure("Debes verificar todos los equipos del envío.", ErrorType.Validation);

        var usuarioId = usuario.UserId!.Value;
        var fecha = Ahora();
        var envio = asignacion.Envio;
        var chofer = asignacion.ChoferInterno.NombreCompleto;
        var recibido = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorChofer, usuarioId, fecha,
            $"El chofer {chofer} verificó y confirmó los {delEnvio.Count} equipos.", ct);
        if (recibido.IsFailure) return recibido;
        var enRuta = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EnTransito, usuarioId, fecha,
            $"En tránsito con el chofer {chofer}.", ct);
        if (enRuta.IsFailure) return enRuta;

        asignacion.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        asignacion.TipoConfirmacion = TipoConfirmacionChoferEnum.Chofer;
        asignacion.FechaConfirmacion = fecha;
        var interno = await db.TransportesInternos.SingleAsync(x => x.TransporteId == asignacion.TransporteId, ct);
        interno.FechaEntregaTransportacion ??= asignacion.FechaEntrega;
        interno.EntregaConfirmada = true;
        interno.FechaConfirmacionEntrega = fecha;
        interno.UsuarioConfirmacionId = usuarioId;
        // En un cambio de chofer en ruta, el transporte pasa al nuevo recién ahora: hasta que
        // confirmara, el que respondía era el anterior.
        if (asignacion.EntregadoPorChoferInternoId is not null)
        {
            interno.ChoferInternoId = asignacion.ChoferInternoId;
            interno.NombreChoferAlMomento = asignacion.ChoferInterno.NombreCompleto;
            interno.NumeroEmpleadoAlMomento = asignacion.ChoferInterno.NumeroEmpleado;
        }
        registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Confirmacion, usuarioId, fecha,
            asignacion.AsignacionChoferId, asignacion.ChoferInternoId, ConUbicacion(dispositivo, request.Latitud, request.Longitud));

        return await GuardarAsync(ct);
    }

    public async Task<Result<EntregaLoteResponse>> EntregarEnTransportacionAsync(
        EntregaLoteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaLoteResponse> Fallo(string error, ErrorType tipo) => Result<EntregaLoteResponse>.Failure(error, tipo);
        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Fallo("Selecciona al menos un envío.", ErrorType.Validation);
        if (request.Latitud is < -90m or > 90m || request.Longitud is < -180m or > 180m)
            return Fallo("La ubicación enviada no es válida.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Activo, ct);
        if (chofer is null) return Fallo("Tu usuario no está vinculado a un chofer activo.", ErrorType.Forbidden);

        var envios = await db.Envios.Include(x => x.EstadoEnvio).Where(x => ids.Contains(x.EnvioId)).ToListAsync(ct);
        var asignaciones = await db.AsignacionesChofer
            .Where(x => ids.Contains(x.EnvioId) && x.Activa && x.ChoferInternoId == chofer.ChoferInternoId
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .ToDictionaryAsync(x => x.EnvioId, ct);

        // Todo o nada: se revisan todos antes de tocar ninguno, y el mensaje dice cuál falló.
        foreach (var id in ids)
        {
            var envio = envios.FirstOrDefault(x => x.EnvioId == id);
            var motivo = envio is null || !asignaciones.ContainsKey(id) ? "no está a tu cargo"
                : envio.Direccion != DireccionEnvioEnum.HaciaTecnologia ? "va hacia una filial, no hacia la sede"
                : envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnTransito ? "ya no está en tránsito"
                : null;
            if (motivo is not null)
                {
                // De lo que no es suyo no se dice ni el número: solo el identificador que mandó.
                var nombre = asignaciones.ContainsKey(id) ? envio!.NumeroEnvio : $"#{id}";
                return Fallo($"El envío {nombre} no puede entregarse en Transportación: {motivo}.", ErrorType.Conflict);
            }
        }

        var fecha = Ahora();
        var ubicacion = ConUbicacion(dispositivo, request.Latitud, request.Longitud);
        foreach (var envio in envios)
        {
            var llegada = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorTransportacion, usuarioId, fecha,
                $"Entregado en Transportación por el chofer {chofer.NombreCompleto}.", ct);
            if (llegada.IsFailure) return Fallo(llegada.Error!, llegada.ErrorType);

            var asignacion = asignaciones[envio.EnvioId];
            asignacion.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
            asignacion.Activa = false;
            asignacion.FechaEntregaDestino = fecha;
            asignacion.FechaFin = fecha;
            registro.Registrar(envio.EnvioId, TiposEventoCustodia.EntregaEnDestino, usuarioId, fecha,
                asignacion.AsignacionChoferId, chofer.ChoferInternoId, ubicacion, "Entregado en Transportación (sede).");
            db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, fecha));
        }

        var guardado = await GuardarAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaLoteResponse>.Success(new EntregaLoteResponse(envios.Count, [.. envios.Select(x => x.NumeroEnvio)]));
    }

    public async Task<Result> EntregarEnFilialAsync(
        int envioId, UbicacionChoferRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        if (request.Latitud is < -90m or > 90m || request.Longitud is < -180m or > 180m)
            return Result.Failure("La ubicación enviada no es válida.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        const string NoCorresponde = "El envío no está en camino hacia una filial a tu cargo.";
        var asignacion = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId && x.Activa
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (asignacion is null || asignacion.ChoferInterno.UsuarioId != usuarioId || !asignacion.ChoferInterno.Activo)
            return Result.Failure(NoCorresponde, ErrorType.Conflict);
        var envio = asignacion.Envio;
        if (envio.Direccion != DireccionEnvioEnum.HaciaFilial || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnTransito)
            return Result.Failure(NoCorresponde, ErrorType.Conflict);

        var fecha = Ahora();
        var filial = envio.UbicacionDestino.Nombre;
        var entregado = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.PendienteRecepcionFilial, usuarioId, fecha,
            $"El chofer {asignacion.ChoferInterno.NombreCompleto} lo entregó en {filial}; falta que la filial verifique los equipos.", ct);
        if (entregado.IsFailure) return entregado;

        // El tramo sigue abierto: el chofer responde hasta que la filial reciba.
        asignacion.FechaEntregaDestino = fecha;
        registro.Registrar(envio.EnvioId, TiposEventoCustodia.EntregaEnDestino, usuarioId, fecha,
            asignacion.AsignacionChoferId, asignacion.ChoferInternoId,
            ConUbicacion(dispositivo, request.Latitud, request.Longitud), $"Entregado en {filial}.");
        return await GuardarAsync(ct);
    }

    public async Task<Result> RechazarEntregaAsync(
        Guid token, RechazarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var validacion = await validarRechazo.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Result.Failure(validacion.ToErrorMessage(), ErrorType.Validation);

        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return error!;
        var pendiente = VerificarPendiente(asignacion);
        if (pendiente.IsFailure) return pendiente;

        var faltantes = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EnvioId == asignacion.EnvioId && request.EnvioEquipoIdsFaltantes.Contains(x.EnvioEquipoId))
            .Select(x => x.Equipo.CodigoActivo ?? x.Equipo.NumeroSerie ?? "#" + x.EnvioEquipoId)
            .ToListAsync(ct);
        if (faltantes.Count != request.EnvioEquipoIdsFaltantes.Distinct().Count())
            return Result.Failure("Uno de los equipos indicados no pertenece al envío.", ErrorType.Validation);

        var motivo = request.Motivo.Trim();
        var detalle = faltantes.Count == 0 ? motivo : $"{motivo} Faltan: {string.Join(", ", faltantes)}.";
        var ubicacion = ConUbicacion(dispositivo, request.Latitud, request.Longitud);

        if (asignacion.EntregadoPorChoferInternoId is int anteriorId)
            return await RechazarCambioEnRutaAsync(asignacion.AsignacionChoferId, anteriorId, motivo, detalle, ubicacion, ct);

        var aplicado = await AplicarRechazoAsync(asignacion, motivo, detalle, ubicacion, ct);
        return aplicado.IsFailure ? aplicado : await GuardarAsync(ct);
    }

    /// <summary>
    /// El envío vuelve al estado desde el que se entregó y la entrega queda rechazada. No guarda.
    /// </summary>
    private async Task<Result> AplicarRechazoAsync(
        AsignacionChofer asignacion, string motivo, string detalle, DatosDispositivo ubicacion, CancellationToken ct)
    {
        var usuarioId = usuario.UserId!.Value;
        var fecha = Ahora();
        var origen = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == asignacion.EstadoOrigenId, ct);
        var vuelta = await maquina.AplicarAsync(asignacion.Envio, origen.Codigo, usuarioId, fecha,
            $"El chofer {asignacion.ChoferInterno.NombreCompleto} no recibió el envío: {motivo}", ct);
        if (vuelta.IsFailure) return vuelta;

        asignacion.Resultado = ResultadoAsignacionChoferEnum.Rechazada;
        asignacion.Activa = false;
        asignacion.FechaFin = fecha;
        asignacion.Motivo = motivo;
        // La entrega no ocurrió: el transporte vuelve a no tener fecha de entrega.
        var interno = await db.TransportesInternos.SingleAsync(x => x.TransporteId == asignacion.TransporteId, ct);
        if (!interno.EntregaConfirmada) interno.FechaEntregaTransportacion = null;
        registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Rechazo, usuarioId, fecha,
            asignacion.AsignacionChoferId, asignacion.ChoferInternoId, ubicacion, detalle);
        return Result.Success();
    }

    /// <summary>
    /// El chofer nuevo no recibió el envío en un cambio de chofer en ruta: lo sigue teniendo el
    /// anterior, así que su asignación vuelve a estar activa.
    /// </summary>
    /// <remarks>
    /// Dos guardados en una transacción: la entrega del nuevo tiene que quedar inactiva en la base
    /// antes de reactivar la del anterior (índice único de asignación activa). Todo se hace dentro
    /// del bloque que la estrategia de reintentos puede repetir, y cada intento parte de cero
    /// leyendo la base: así un reintento no encuentra cambios "ya guardados" que en realidad se
    /// deshicieron, ni da por hecho un rechazo que no quedó.
    /// </remarks>
    private async Task<Result> RechazarCambioEnRutaAsync(
        int asignacionId, int choferAnteriorId, string motivo, string detalle, DatosDispositivo ubicacion, CancellationToken ct)
    {
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                var asignacion = await db.AsignacionesChofer
                    .Include(x => x.ChoferInterno)
                    .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
                    .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
                var pendiente = VerificarPendiente(asignacion);
                if (pendiente.IsFailure) throw new OperacionRevertida(pendiente);
                var aplicado = await AplicarRechazoAsync(asignacion, motivo, detalle, ubicacion, ct);
                if (aplicado.IsFailure) throw new OperacionRevertida(aplicado);
                await db.SaveChangesAsync(ct);

                var anterior = await db.AsignacionesChofer
                    .Where(x => x.EnvioId == asignacion.EnvioId && x.ChoferInternoId == choferAnteriorId
                        && x.Resultado == ResultadoAsignacionChoferEnum.Reemplazada)
                    .OrderByDescending(x => x.AsignacionChoferId)
                    .FirstOrDefaultAsync(ct);
                if (anterior is null) return;
                anterior.Activa = true;
                anterior.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
                anterior.FechaFin = null;
                await db.SaveChangesAsync(ct);
            }, ct);
            return Result.Success();
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return revertida.Resultado;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure(YaProcesada, ErrorType.Conflict);
        }
    }

    /// <summary>
    /// La asignación del token, solo si es de este usuario. A cualquier otro se le responde igual
    /// que si el token no existiera —no se confirma que la entrega exista— y el intento queda
    /// registrado aunque la operación falle.
    /// </summary>
    private async Task<(AsignacionChofer? Asignacion, Result? Error)> BuscarPropiaAsync(
        Guid token, DatosDispositivo dispositivo, CancellationToken ct)
    {
        if (usuario.UserId is not Guid usuarioId)
            return (null, Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized));

        var asignacion = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionOrigen)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .FirstOrDefaultAsync(x => x.TokenQr == token, ct);
        if (asignacion is null) return (null, Result.Failure(NoEsTuya, ErrorType.NotFound));

        if (asignacion.ChoferInterno.UsuarioId != usuarioId)
        {
            registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuarioId, Ahora(),
                asignacion.AsignacionChoferId, null, dispositivo,
                $"Intentó abrir la entrega asignada a {asignacion.ChoferInterno.NombreCompleto}.");
            await unitOfWork.SaveChangesAsync(ct);
            return (null, Result.Failure(NoEsTuya, ErrorType.NotFound));
        }
        return (asignacion, null);
    }

    private static Result VerificarPendiente(AsignacionChofer asignacion)
    {
        if (asignacion.Resultado == ResultadoAsignacionChoferEnum.Reemplazada)
            return Result.Failure(Reasignada, ErrorType.Conflict);
        if (!asignacion.ChoferInterno.Activo)
            return Result.Failure("Tu chofer está desactivado en el sistema. Habla con Transportación.", ErrorType.Conflict);
        if (!asignacion.Activa || asignacion.Resultado != ResultadoAsignacionChoferEnum.Pendiente
            || asignacion.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EntregadoAChofer)
            return Result.Failure(YaProcesada, ErrorType.Conflict);
        return Result.Success();
    }

    /// <summary>
    /// Deja al usuario como chofer en UsuariosReferencia la primera vez que entra, para que el
    /// administrador de la flota lo encuentre en la lista y lo vincule.
    /// </summary>
    private async Task RegistrarUsuarioChoferAsync(Guid usuarioId, CancellationToken ct)
    {
        var existente = await db.UsuariosReferencia.FirstOrDefaultAsync(x => x.UsuarioExternoId == usuarioId, ct);
        var nombre = Recortar(usuario.Name ?? usuario.Email ?? "Chofer sin nombre", 150);
        if (existente is null)
        {
            db.UsuariosReferencia.Add(new UsuarioReferencia
            {
                UsuarioExternoId = usuarioId,
                NombreCompleto = nombre,
                Correo = usuario.Email is null ? null : Recortar(usuario.Email, 254),
                EsChofer = true,
                Activo = true,
                FechaUltimaSincronizacion = Ahora(),
                Origen = "AUTHMANAGER"
            });
        }
        else if (!existente.EsChofer)
        {
            existente.EsChofer = true;
            existente.FechaUltimaSincronizacion = Ahora();
        }
        else return;
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dos pantallas del mismo chofer entrando a la vez: la otra ya lo registró.
            db.ChangeTracker.Clear();
        }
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
            return Result.Failure(YaProcesada, ErrorType.Conflict);
        }
    }

    private static DatosDispositivo ConUbicacion(DatosDispositivo d, decimal? latitud, decimal? longitud) =>
        d with { Latitud = latitud ?? d.Latitud, Longitud = longitud ?? d.Longitud };

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    private static string Recortar(string valor, int largo) => valor.Length <= largo ? valor : valor[..largo];
}
