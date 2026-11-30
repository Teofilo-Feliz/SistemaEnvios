using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Trámite y Archivo: recoge en Transportación los envíos internos que van hacia Tecnología y los
/// lleva. Quién lleva cada envío lo dice su <see cref="TrasladoTramite"/> activo.
/// </summary>
public sealed class TramiteService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    IValidator<RecogerRequest> validarRecogida,
    IValidator<EntregarTramiteRequest> validarEntrega,
    IValidator<EntregarEnNombreRequest> validarEnNombre) : ITramiteService
{
    public const string AccionRecogido = "RECOGIDO";
    public const string AccionEntregado = "ENTREGADO";
    public const string AccionEntregadoEnNombre = "ENTREGADO_EN_NOMBRE";

    /// <summary>República Dominicana no tiene horario de verano: siempre UTC−4 (como ChoferService).</summary>
    private static readonly TimeSpan DesfaseRepublicaDominicana = TimeSpan.FromHours(-4);
    private const int DiasHistorialPorDefecto = 7;
    private const int DiasHistorialMaximo = 92;

    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";
    private const string SoloTramiteEntrega = "Solo Trámite y Archivo puede entregar envíos en Tecnología.";
    private const string NoLoLlevas = "no lo llevas encima";
    private const string NoEnTransportacion = "no está en Transportación";
    private const string FaltanEquipos = "faltan equipos por verificar";
    private const string TecnologiaRecibiendo = "Tecnología ya lo está recibiendo";
    private const string EquiposNoCoinciden = "los equipos indicados no son los del envío";
    private const string YaReportadoSinEquipos = "ya se reportó sin equipos";
    private const string IndiceTrasladoActivo = "UX_TrasladosTramite_EnvioActivo";
    private const int LargoNombre = 200;

    public async Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        static Result<PendientesTramiteResponse> Fallo(string error, ErrorType tipo) => Result<PendientesTramiteResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        // Trámite y Archivo opera; Global (superadministrador) también puede, como en todo el sistema.
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo("Solo Trámite y Archivo puede consultar los traslados a Tecnología.", ErrorType.Forbidden);

        var enTransportacion = await PorRecogerQuery()
            .Select(x => new
            {
                x.EnvioId,
                x.NumeroEnvio,
                Filial = x.UbicacionOrigen.Nombre,
                Llegada = db.HistorialEstadosEnvio
                    .Where(h => h.EnvioId == x.EnvioId && h.EstadoEnvioId == x.EstadoEnvioId)
                    .Max(h => (DateTime?)h.Fecha),
                Respaldo = x.FechaModificacion ?? x.FechaCreacion
            })
            .ToListAsync(ct);
        var traslados = await db.TrasladosTramite.AsNoTracking()
            .Where(x => x.Activo && x.FechaEntrega == null)
            .Select(x => new { x.EnvioId, x.UsuarioId, x.NombreUsuario, x.FechaRecogida, x.Envio.NumeroEnvio, Filial = x.Envio.UbicacionOrigen.Nombre })
            .ToListAsync(ct);

        var ids = enTransportacion.Select(x => x.EnvioId).Concat(traslados.Select(x => x.EnvioId)).Distinct().ToList();
        var equipos = (await db.EnvioEquipos.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId))
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new
            {
                x.EnvioId,
                Respuesta = new EquipoTramiteResponse(x.EnvioEquipoId, x.Equipo.TipoEquipo.Nombre, x.Equipo.NumeroSerie,
                    x.Equipo.CodigoActivo, db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId))
            })
            .ToListAsync(ct))
            .ToLookup(x => x.EnvioId);
        var sinEquipos = await SinEquiposParaRecoger.EntreAsync(db, [.. enTransportacion.Select(x => x.EnvioId)], ct);

        IReadOnlyList<EquipoTramiteResponse> Equipos(int envioId) => [.. equipos[envioId].Select(x => x.Respuesta)];

        var porRecoger = enTransportacion
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.Llegada ?? x.Respaldo,
                sinEquipos.Contains(x.EnvioId), null, Equipos(x.EnvioId)))
            .OrderBy(x => x.SinEquiposParaRecoger).ThenBy(x => x.Desde)
            .ToList();
        var llevoEncima = traslados.Where(x => x.UsuarioId == usuarioId)
            .OrderBy(x => x.FechaRecogida)
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.FechaRecogida, false, null, Equipos(x.EnvioId)))
            .ToList();
        var deCompaneros = traslados.Where(x => x.UsuarioId != usuarioId)
            .OrderBy(x => x.FechaRecogida)
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.FechaRecogida, false, x.NombreUsuario, Equipos(x.EnvioId)))
            .ToList();
        return Result<PendientesTramiteResponse>.Success(new PendientesTramiteResponse(porRecoger, llevoEncima, deCompaneros));
    }

    public async Task<Result<RecogerResponse>> RecogerAsync(
        RecogerRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<RecogerResponse> Fallo(string error, ErrorType tipo) => Result<RecogerResponse>.Failure(error, tipo);
        // El validador no revisa los elementos nulos de las listas: aquí no se lanza, se rechaza.
        if (request?.Envios is null || request.Envios.Any(x => x?.Equipos is null || x.Equipos.Any(e => e is null)))
            return Fallo("La solicitud de recogida no es válida.", ErrorType.Validation);
        var validacion = await validarRecogida.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (request.Envios.Select(x => x.EnvioId).Distinct().Count() != request.Envios.Count)
            return Fallo("Cada envío solo puede ir una vez en el lote.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        if (await alcance.ResolverPerfilAsync(ct) is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo("Solo Trámite y Archivo puede recoger envíos en Transportación.", ErrorType.Forbidden);

        var ids = request.Envios.Select(x => x.EnvioId).ToList();
        var envios = await db.Envios
            .Include(x => x.EstadoEnvio)
            .Include(x => x.Transporte).ThenInclude(x => x!.TipoTransporte)
            .Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, ct);
        var equiposDelLote = (await db.EnvioEquipos.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId))
            .Select(x => new { x.EnvioEquipoId, x.EnvioId })
            .ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);
        var recogidosPor = await db.TrasladosTramite.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Activo)
            .ToDictionaryAsync(x => x.EnvioId, x => x.NombreUsuario, ct);
        var conRecepcion = (await db.Recepciones.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId))
            .Select(x => x.EnvioId)
            .ToListAsync(ct)).ToHashSet();
        // Un faltante al recoger en un envío que sigue en Transportación solo sale de un intento
        // con todo "Falta": Trámite ya lo reportó y no lo vuelve a intentar (§10.1).
        var yaReportados = (await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.FaltanteEnRecogida)
            .Select(x => x.EnvioId)
            .ToListAsync(ct)).ToHashSet();

        // Todo o nada: se revisa el lote entero antes de tocar nada, y el mensaje dice cuál falló.
        foreach (var pedido in request.Envios)
        {
            envios.TryGetValue(pedido.EnvioId, out var envio);
            // De lo que está fuera de su tramo no se dice ni el número: solo el identificador que mandó.
            var visible = envio is not null && EsDelTramo(envio)
                && (EstadoEnvioCodigos.EtapasTramite.Contains(envio.EstadoEnvio.Codigo) || recogidosPor.ContainsKey(envio.EnvioId));
            var nombre = visible ? envio!.NumeroEnvio : $"#{pedido.EnvioId}";
            string Mensaje(string motivo) => $"El envío {nombre} no puede recogerse: {motivo}.";

            // Primero quién lo tiene: si otro se adelantó, "no está en Transportación" no le diría por qué.
            if (recogidosPor.TryGetValue(pedido.EnvioId, out var quien))
                return Fallo(Mensaje($"ya lo recogió {quien}"), ErrorType.Conflict);
            if (envio is null || !EsDelTramo(envio) || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.RecibidoPorTransportacion)
                return Fallo(Mensaje(NoEnTransportacion), ErrorType.Conflict);
            // Tecnología abrió la recepción por respaldo: los equipos ya son suyos.
            if (conRecepcion.Contains(envio.EnvioId))
                return Fallo(Mensaje(TecnologiaRecibiendo), ErrorType.Conflict);
            // Sin equipos para recoger: si aparecen, lo recibe Tecnología por respaldo, con motivo.
            if (yaReportados.Contains(envio.EnvioId))
                return Fallo(Mensaje(YaReportadoSinEquipos), ErrorType.Conflict);

            var delEnvio = equiposDelLote[envio.EnvioId].ToHashSet();
            var pedidos = pedido.Equipos.Select(x => x.EnvioEquipoId).ToList();
            if (pedidos.Any(x => !delEnvio.Contains(x)) || pedidos.Distinct().Count() != pedidos.Count)
                return Fallo(Mensaje(EquiposNoCoinciden), ErrorType.Validation);
            if (pedidos.Count != delEnvio.Count)
                return Fallo(Mensaje(FaltanEquipos), ErrorType.Validation);
        }
        if (!await maquina.EstaConfiguradaAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo, ct))
            return Fallo($"La transición de {EstadoEnvioCodigos.RecibidoPorTransportacion} a {EstadoEnvioCodigos.RecibidoPorTramiteArchivo} no está configurada.", ErrorType.Conflict);

        var fecha = Ahora();
        var quienRecoge = NombreUsuario();
        var ubicacion = dispositivo with { Latitud = request.Latitud ?? dispositivo.Latitud, Longitud = request.Longitud ?? dispositivo.Longitud };
        var observacion = $"Recogido en Transportación por {quienRecoge} (Trámite y Archivo).";
        var recogidos = new List<string>();
        var sinEquipos = new List<string>();
        foreach (var pedido in request.Envios)
        {
            var envio = envios[pedido.EnvioId];
            var problemas = pedido.Equipos.Where(x => x.Resultado != ResultadoRecogidaEquipoEnum.Recibido).ToList();
            foreach (var equipo in problemas)
                db.Incidencias.Add(IncidenciaDeRecogida(envio.EnvioId, equipo, usuarioId, fecha));
            // "Incompleto" y "Dañado" están y viajan; solo "Falta" deja el equipo en Transportación.
            var nadaQueLlevar = pedido.Equipos.All(x => x.Resultado == ResultadoRecogidaEquipoEnum.Falta);
            if (problemas.Count > 0)
            {
                var resumen = ResumenProblemas(problemas);
                registro.Registrar(envio.EnvioId, TiposEventoCustodia.FaltanteEnRecogida, usuarioId, fecha, dispositivo: ubicacion,
                    observaciones: $"{quienRecoge} encontró equipos con problema al recoger en Transportación: {resumen}.");
                db.Notificaciones.Add(AvisosDeCustodia.FaltanteEnRecogida(envio, resumen, !nadaQueLlevar, pedido.Equipos.Count, fecha));
            }

            // Si no hay nada que llevar, el envío se queda en Transportación y Trámite no responde por
            // él: le toca a Tecnología, por respaldo. Se toca el envío (como RecepcionService.TocarEnvio)
            // para que cambie su RowVersion: otra recogida o reporte a la vez choca al guardar en vez
            // de quedar los dos (en SQL Server; la base en memoria no comprueba la versión).
            if (nadaQueLlevar)
            {
                envio.FechaModificacion = fecha;
                envio.UsuarioModificacionId = usuarioId;
                db.Notificaciones.Add(AvisosDeCustodia.SinEquiposParaRecogerATecnologia(envio, fecha));
                sinEquipos.Add(envio.NumeroEnvio);
                continue;
            }

            var paso = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorTramiteArchivo, usuarioId, fecha, observacion, ct);
            if (paso.IsFailure)
            {
                db.ChangeTracker.Clear();
                return Fallo(paso.Error!, paso.ErrorType);
            }
            db.TrasladosTramite.Add(new TrasladoTramite
            {
                EnvioId = envio.EnvioId,
                UsuarioId = usuarioId,
                NombreUsuario = quienRecoge,
                FechaRecogida = fecha,
                Activo = true
            });
            registro.Registrar(envio.EnvioId, TiposEventoCustodia.RecogidaTramite, usuarioId, fecha, dispositivo: ubicacion, observaciones: observacion);
            recogidos.Add(envio.NumeroEnvio);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException
            || (ex.InnerException?.Message ?? ex.Message).Contains(IndiceTrasladoActivo, StringComparison.OrdinalIgnoreCase))
        {
            // Otro de Trámite recogió alguno entre la revisión y el guardado.
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, envios, ct), ErrorType.Conflict);
        }
        return Result<RecogerResponse>.Success(new RecogerResponse(recogidos, sinEquipos));
    }

    public async Task<Result<EntregaLoteResponse>> EntregarAsync(
        EntregarTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaLoteResponse> Fallo(string error, ErrorType tipo) => Result<EntregaLoteResponse>.Failure(error, tipo);
        if (request?.EnvioIds is null) return Fallo("La solicitud de entrega no es válida.", ErrorType.Validation);
        var validacion = await validarEntrega.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (request.EnvioIds.Distinct().Count() != request.EnvioIds.Count)
            return Fallo("Cada envío solo puede ir una vez en el lote.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        if (await alcance.ResolverPerfilAsync(ct) is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo(SoloTramiteEntrega, ErrorType.Forbidden);

        var ids = request.EnvioIds.ToList();
        var envios = await EnviosAsync(ids, ct);
        var traslados = await db.TrasladosTramite
            .Where(x => ids.Contains(x.EnvioId) && x.Activo)
            .ToDictionaryAsync(x => x.EnvioId, ct);

        // Todo o nada: se revisa el lote entero antes de tocar nada, y el mensaje dice cuál falló.
        foreach (var id in ids)
        {
            envios.TryGetValue(id, out var envio);
            traslados.TryGetValue(id, out var traslado);
            var motivo = MotivoParaNoEntregar(envio, traslado);
            // Solo "Entregué" sobre lo propio; lo de un compañero va por "en nombre de", con motivo.
            if (motivo is null && traslado!.UsuarioId != usuarioId)
                motivo = $"lo lleva {traslado.NombreUsuario} (usa «Entregar en nombre de»)";
            if (motivo is not null) return Fallo(NoPuedeEntregarse(id, envio, traslado, motivo), ErrorType.Conflict);
        }
        if (!await maquina.EstaConfiguradaAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia, ct))
            return Fallo($"La transición de {EstadoEnvioCodigos.RecibidoPorTramiteArchivo} a {EstadoEnvioCodigos.EntregadoATecnologia} no está configurada.", ErrorType.Conflict);

        var fecha = Ahora();
        var ubicacion = dispositivo with { Latitud = request.Latitud ?? dispositivo.Latitud, Longitud = request.Longitud ?? dispositivo.Longitud };
        var observacion = $"Entregado en Tecnología por {NombreUsuario()} (Trámite y Archivo).";
        var entregados = new List<string>();
        foreach (var id in ids)
        {
            var paso = await AplicarEntregaAsync(envios[id], traslados[id], usuarioId, fecha, observacion, ubicacion, ct);
            if (paso.IsFailure)
            {
                db.ChangeTracker.Clear();
                return Fallo(paso.Error!, paso.ErrorType);
            }
            entregados.Add(envios[id].NumeroEnvio);
        }

        var guardado = await GuardarEntregaAsync(ct);
        return guardado.IsFailure
            ? Fallo(guardado.Error!, guardado.ErrorType)
            : Result<EntregaLoteResponse>.Success(new EntregaLoteResponse(entregados.Count, entregados));
    }

    public async Task<Result> EntregarEnNombreAsync(
        EntregarEnNombreRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        if (request is null) return Result.Failure("La solicitud de entrega no es válida.", ErrorType.Validation);
        var validacion = await validarEnNombre.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Result.Failure(validacion.ToErrorMessage(), ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Result.Failure(SinUsuario, ErrorType.Unauthorized);
        if (await alcance.ResolverPerfilAsync(ct) is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Result.Failure(SoloTramiteEntrega, ErrorType.Forbidden);

        var envios = await EnviosAsync([request.EnvioId], ct);
        envios.TryGetValue(request.EnvioId, out var envio);
        var traslado = await db.TrasladosTramite.FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId && x.Activo, ct);
        var motivo = MotivoParaNoEntregar(envio, traslado, "nadie de Trámite y Archivo lo lleva encima");
        if (motivo is not null)
            return Result.Failure(NoPuedeEntregarse(request.EnvioId, envio, traslado, motivo), ErrorType.Conflict);
        if (traslado!.UsuarioId == usuarioId)
            return Result.Failure("Usa «Entregué en Tecnología» para tus propios envíos.", ErrorType.Conflict);

        // Recortado, igual que lo mide el validador: cabe en la columna de 500.
        var porQue = request.Motivo.Trim();
        var fecha = Ahora();
        var observacion = $"Entregado en Tecnología por {NombreUsuario()} en nombre de {traslado.NombreUsuario}: {porQue}";
        var paso = await AplicarEntregaAsync(envio!, traslado, usuarioId, fecha, observacion, dispositivo, ct);
        if (paso.IsFailure)
        {
            db.ChangeTracker.Clear();
            return paso;
        }
        traslado.EntregadoPorUsuarioId = usuarioId;
        traslado.MotivoEntregaEnNombre = porQue;
        return await GuardarEntregaAsync(ct);
    }

    public async Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(
        DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        static Result<HistorialTramiteResponse> Fallo(string error, ErrorType tipo) => Result<HistorialTramiteResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo("Solo Trámite y Archivo puede consultar su historial de traslados.", ErrorType.Forbidden);

        // El día se cuenta en hora local, no en UTC, igual que el historial del chofer.
        var hoy = DateOnly.FromDateTime(Ahora().Add(DesfaseRepublicaDominicana));
        var ultimo = hasta ?? hoy;
        var primero = desde ?? ultimo.AddDays(-(DiasHistorialPorDefecto - 1));
        if (primero > ultimo) return Fallo("La fecha inicial no puede ser posterior a la final.", ErrorType.Validation);
        if (ultimo.DayNumber - primero.DayNumber + 1 > DiasHistorialMaximo)
            return Fallo($"El historial se consulta por un máximo de {DiasHistorialMaximo} días.", ErrorType.Validation);
        var inicio = primero.ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;
        var fin = ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;

        // Lo que hizo el usuario: lo que recogió, lo que entregó él mismo y lo que entregó en nombre
        // de otro. Lo que un compañero entregó en su nombre no es suyo: al dueño le queda la recogida.
        var filas = await db.TrasladosTramite.AsNoTracking()
            .Where(x => (x.UsuarioId == usuarioId && x.FechaRecogida >= inicio && x.FechaRecogida < fin)
                || (x.FechaEntrega >= inicio && x.FechaEntrega < fin
                    && (x.EntregadoPorUsuarioId == usuarioId || (x.EntregadoPorUsuarioId == null && x.UsuarioId == usuarioId))))
            .Select(x => new
            {
                x.UsuarioId,
                x.FechaRecogida,
                x.FechaEntrega,
                x.EntregadoPorUsuarioId,
                x.Envio.NumeroEnvio,
                Filial = x.Envio.UbicacionOrigen.Nombre,
                Equipos = x.Envio.Equipos.Count
            })
            .ToListAsync(ct);

        bool EnRango(DateTime fecha) => fecha >= inicio && fecha < fin;
        var movimientos = new List<MovimientoTramite>();
        foreach (var f in filas)
        {
            if (f.UsuarioId == usuarioId && EnRango(f.FechaRecogida))
                movimientos.Add(new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionRecogido, f.FechaRecogida, f.Equipos));
            if (f.FechaEntrega is not DateTime entrega || !EnRango(entrega)) continue;
            if (f.EntregadoPorUsuarioId == usuarioId)
                movimientos.Add(new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionEntregadoEnNombre, entrega, f.Equipos));
            else if (f.EntregadoPorUsuarioId is null && f.UsuarioId == usuarioId)
                movimientos.Add(new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionEntregado, entrega, f.Equipos));
        }

        var dias = movimientos
            .GroupBy(x => DateOnly.FromDateTime(x.Fecha.Add(DesfaseRepublicaDominicana)))
            .OrderByDescending(x => x.Key)
            .Select(x => new DiaHistorialTramite(x.Key, [.. x.OrderByDescending(m => m.Fecha)]))
            .ToList();
        return Result<HistorialTramiteResponse>.Success(new HistorialTramiteResponse(dias));
    }

    private Task<Dictionary<int, Envio>> EnviosAsync(List<int> ids, CancellationToken ct) => db.Envios
        .Include(x => x.EstadoEnvio)
        .Include(x => x.Transporte).ThenInclude(x => x!.TipoTransporte)
        .Where(x => ids.Contains(x.EnvioId))
        .ToDictionaryAsync(x => x.EnvioId, ct);

    /// <summary>Por qué no puede entregarse, sin mirar de quién es el traslado; null si puede.</summary>
    private static string? MotivoParaNoEntregar(Envio? envio, TrasladoTramite? traslado, string sinTraslado = NoLoLlevas)
    {
        if (envio is null || !EsDelTramo(envio) || traslado is null) return sinTraslado;
        if (traslado.FechaEntrega is not null) return "ya fue entregado en Tecnología";
        if (envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.RecibidoPorTramiteArchivo) return "ya no está a cargo de Trámite y Archivo";
        return null;
    }

    /// <summary>De lo que está fuera de su tramo no se dice ni el número: solo el identificador que mandó.</summary>
    private static string NoPuedeEntregarse(int envioId, Envio? envio, TrasladoTramite? traslado, string motivo)
    {
        var visible = envio is not null && EsDelTramo(envio)
            && (EstadoEnvioCodigos.EtapasTramite.Contains(envio.EstadoEnvio.Codigo) || traslado is not null);
        return $"El envío {(visible ? envio!.NumeroEnvio : $"#{envioId}")} no puede entregarse en Tecnología: {motivo}.";
    }

    /// <remarks>
    /// El traslado sigue activo: lo desactiva Tecnología al completar la recepción. "Llevo encima"
    /// es activo y sin <see cref="TrasladoTramite.FechaEntrega"/>.
    /// </remarks>
    private async Task<Result> AplicarEntregaAsync(Envio envio, TrasladoTramite traslado, Guid usuarioId, DateTime fecha,
        string observacion, DatosDispositivo dispositivo, CancellationToken ct)
    {
        var paso = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoATecnologia, usuarioId, fecha, observacion, ct);
        if (paso.IsFailure) return paso;
        traslado.FechaEntrega = fecha;
        registro.Registrar(envio.EnvioId, TiposEventoCustodia.EntregaTecnologiaTramite, usuarioId, fecha, dispositivo: dispositivo, observaciones: observacion);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologiaPorTramite(envio, fecha));
        return Result.Success();
    }

    private async Task<Result> GuardarEntregaAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Otro (el dueño o un compañero en su nombre) entregó alguno entre la revisión y el guardado.
            db.ChangeTracker.Clear();
            return Result.Failure("Los envíos cambiaron mientras guardabas. Actualiza para ver cómo quedaron e intenta de nuevo.", ErrorType.Conflict);
        }
    }

    /// <summary>
    /// Lo que espera en Transportación a que Trámite lo recoja: internos hacia Tecnología, salvo los
    /// que Tecnología ya empezó a recibir por respaldo.
    /// </summary>
    private IQueryable<Envio> PorRecogerQuery() => db.Envios.AsNoTracking().Where(x =>
        x.Direccion == DireccionEnvioEnum.HaciaTecnologia
        && x.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTransportacion
        && x.Transporte != null
        && x.Transporte.TipoTransporte.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional
        && !db.Recepciones.Any(r => r.EnvioId == x.EnvioId));

    /// <summary>Hacia Tecnología por transporte institucional: el único tramo en el que actúa Trámite.</summary>
    private static bool EsDelTramo(Envio envio) =>
        envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
        && envio.Transporte?.TipoTransporte?.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional;

    /// <remarks>
    /// Ligada al equipo y no al tramo: CK_Incidencias_UnSoloAlcance no admite las dos cosas.
    /// El comentario se guarda recortado, igual que lo mide el validador.
    /// </remarks>
    /// <summary>"1 faltante, 1 incompleto y 2 dañados": lo que encontró Trámite, para el aviso y el evento.</summary>
    private static string ResumenProblemas(IReadOnlyCollection<EquipoRecogidoRequest> problemas)
    {
        string Parte(ResultadoRecogidaEquipoEnum resultado, string uno, string varios)
        {
            var n = problemas.Count(x => x.Resultado == resultado);
            return n == 0 ? "" : $"{n} {(n == 1 ? uno : varios)}";
        }
        var partes = new[]
        {
            Parte(ResultadoRecogidaEquipoEnum.Falta, "faltante", "faltantes"),
            Parte(ResultadoRecogidaEquipoEnum.Incompleto, "incompleto", "incompletos"),
            Parte(ResultadoRecogidaEquipoEnum.Danado, "dañado", "dañados")
        }.Where(x => x.Length > 0).ToList();
        return partes.Count == 1 ? partes[0] : $"{string.Join(", ", partes[..^1])} y {partes[^1]}";
    }

    private static Incidencia IncidenciaDeRecogida(int envioId, EquipoRecogidoRequest equipo, Guid usuarioId, DateTime fecha)
    {
        var comentario = equipo.Comentario!.Trim();
        // INCOMPLETO y no FALTANTE: FALTANTE marca el equipo como ausente en todo el sistema (la
        // recepción, el chofer, "sin equipos para recoger"), y este sí viaja.
        var (tipo, prefijo) = equipo.Resultado switch
        {
            ResultadoRecogidaEquipoEnum.Falta => (TiposIncidencia.Faltante, "Falta al recoger en Transportación"),
            ResultadoRecogidaEquipoEnum.Incompleto => (TiposIncidencia.Incompleto, "Incompleto al recoger en Transportación"),
            _ => (TiposIncidencia.Dano, "Dañado al recoger en Transportación")
        };
        return new Incidencia
        {
            EnvioId = envioId,
            EnvioEquipoId = equipo.EnvioEquipoId,
            Tipo = tipo,
            Descripcion = $"{prefijo}: {comentario}",
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
    }

    /// <summary>
    /// El mensaje tras un choque al guardar: si otro de Trámite quedó con alguno, se dice quién;
    /// si no, que algo cambió (puede ser otra operación sobre el envío).
    /// </summary>
    private async Task<string> ChoqueAlGuardarAsync(List<int> ids, Dictionary<int, Envio> envios, CancellationToken ct)
    {
        var otro = await db.TrasladosTramite.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Activo)
            .Select(x => new { x.EnvioId, x.NombreUsuario })
            .FirstOrDefaultAsync(ct);
        return otro is null
            ? "Los envíos cambiaron mientras guardabas. Actualiza para ver cómo quedaron e intenta de nuevo."
            : $"El envío {envios[otro.EnvioId].NumeroEnvio} no puede recogerse: ya lo recogió {otro.NombreUsuario}.";
    }

    private string NombreUsuario()
    {
        var nombre = (string.IsNullOrWhiteSpace(usuario.Name) ? usuario.Email : usuario.Name)?.Trim();
        if (string.IsNullOrWhiteSpace(nombre)) nombre = "Usuario de Trámite y Archivo";
        return nombre.Length <= LargoNombre ? nombre : nombre[..LargoNombre];
    }

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;
}
