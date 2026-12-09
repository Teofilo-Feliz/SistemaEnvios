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
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Envios;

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
    IValidator<EntregarEnNombreRequest> validarEnNombre,
    SemaforoEtapaService semaforos) : ITramiteService
{
    public const string AccionRecogido = "RECOGIDO";
    public const string AccionEntregado = "ENTREGADO";
    public const string AccionEntregadoEnNombre = "ENTREGADO_EN_NOMBRE";

    /// <summary>República Dominicana no tiene horario de verano: siempre UTC−4 (como ChoferService).</summary>
    private static readonly TimeSpan DesfaseRepublicaDominicana = TimeSpan.FromHours(-4);
    private const int DiasHistorialMaximo = 92;

    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";
    private const string SoloTramiteEntrega = "Solo Trámite y Archivo puede entregar envíos en Tecnología.";
    private const string NoLoLlevas = "no lo llevas encima";
    private const string NoEnTransportacion = "no está en Transportación";
    private const string FaltanEquipos = "faltan equipos por verificar";
    private const string TecnologiaRecibiendo = "Tecnología ya lo está recibiendo";
    private const string EquiposNoCoinciden = "los equipos indicados no son los del envío";
    private const string IndiceTrasladoActivo = "UX_TrasladosTramite_EnvioActivo";
    private const int LargoNombre = 200;

    /// <summary>
    /// Intentos para dar con un código libre: con 31^6 combinaciones y pocos lotes vivos a la vez,
    /// chocar tantas veces seguidas solo puede ser una falla (mismo criterio que CodigoEntregaSede).
    /// </summary>
    private const int IntentosCodigo = 20;

    public async Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(Guid? usuarioFiltro = null, CancellationToken ct = default)
    {
        static Result<PendientesTramiteResponse> Fallo(string error, ErrorType tipo) => Result<PendientesTramiteResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid propio) return Fallo(SinUsuario, ErrorType.Unauthorized);
        // Trámite y Archivo opera; Global (superadministrador) también puede, como en todo el sistema.
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo("Solo Trámite y Archivo puede consultar los traslados a Tecnología.", ErrorType.Forbidden);
        // Global puede acotar a un usuario de Trámite: lo que lleva encima y sus lotes por confirmar
        // (los que recogió o entregó). Lo que espera en Transportación no es de nadie y no cambia.
        if (perfil != PerfilAlcance.Global && usuarioFiltro is Guid otro && otro != propio)
            return Fallo("Solo puedes consultar tus propios traslados.", ErrorType.Forbidden);
        var filtro = perfil == PerfilAlcance.Global ? usuarioFiltro : null;
        var usuarioId = propio;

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
            .Where(x => filtro == null || x.UsuarioId == filtro)
            .Select(x => new { x.EnvioId, x.UsuarioId, x.NombreUsuario, x.FechaRecogida, x.Envio.NumeroEnvio, Filial = x.Envio.UbicacionOrigen.Nombre })
            .ToListAsync(ct);
        // Quien entregó y el dueño del traslado ven lo suyo: son los que pueden volver a mostrar el
        // QR. Global (superadministrador) ve todos los lotes, para refrescar el de cualquiera si
        // quien entregó no puede (sin el código, Tecnología no lo recibe); el código de un lote
        // ajeno no le llega aquí, sino al renovar.
        var global = perfil == PerfilAlcance.Global;
        var porConfirmar = await PorConfirmarQuery().AsNoTracking()
            .Where(x => global || x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId)
            .Where(x => filtro == null || x.UsuarioId == filtro || x.EntregadoPorUsuarioId == filtro)
            .Select(x => new
            {
                x.EnvioId, x.TokenEntrega, x.CodigoEntrega, x.FechaCodigoEntrega, x.VenceCodigoEntrega, FechaEntrega = x.FechaEntrega!.Value,
                x.Envio.NumeroEnvio, Filial = x.Envio.UbicacionOrigen.Nombre, x.NombreUsuario, x.EntregadoPorUsuarioId, x.UsuarioId,
                x.EscaneoEntregaPorUsuarioId, x.NombreEscaneoEntrega, x.FechaEscaneoEntrega
            })
            .ToListAsync(ct);
        // Quien está frente a soporte por cada envío, con el mismo nombre que verá Tecnología.
        var entregadoPor = await RecepcionTramiteService.QuienEntregoAsync(db,
            [.. porConfirmar.Select(x => new RecepcionTramiteService.EntregaDeTraslado(x.EnvioId, x.NombreUsuario, x.EntregadoPorUsuarioId))], ct);

        var ids = enTransportacion.Select(x => x.EnvioId).Concat(traslados.Select(x => x.EnvioId))
            .Concat(porConfirmar.Select(x => x.EnvioId)).Distinct().ToList();
        var equipos = (await PorVerificar(ids)
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new
            {
                x.EnvioId,
                Respuesta = new EquipoTramiteResponse(x.EnvioEquipoId, x.Equipo.TipoEquipo.Nombre, x.Equipo.NumeroSerie,
                    x.Equipo.CodigoActivo, db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId))
            })
            .ToListAsync(ct))
            .ToLookup(x => x.EnvioId);
        // Lo ya reportado como faltante no se verifica, pero se dice: un envío al que le faltan
        // equipos (o todos) sigue su camino con esa incidencia, y Trámite tiene que saberlo.
        var faltantes = (await db.EnvioEquipos.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId)
                    && db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
                .GroupBy(x => x.EnvioId)
                .Select(g => new { EnvioId = g.Key, Cantidad = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => x.EnvioId, x => x.Cantidad);

        // Semáforo del tiempo objetivo por etapa (diseño §5): una sola consulta para todas las tarjetas.
        var medidas = await semaforos.MedirAsync(ids, ct);

        IReadOnlyList<EquipoTramiteResponse> Equipos(int envioId) => [.. equipos[envioId].Select(x => x.Respuesta)];
        int Faltantes(int envioId) => faltantes.GetValueOrDefault(envioId);
        string? Semaforo(int envioId) => medidas.GetValueOrDefault(envioId)?.Semaforo;
        int? Horas(int envioId) => medidas.GetValueOrDefault(envioId)?.Horas;

        var porRecoger = enTransportacion
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.Llegada ?? x.Respaldo,
                Faltantes(x.EnvioId), null, Equipos(x.EnvioId), Semaforo(x.EnvioId), Horas(x.EnvioId)))
            .OrderBy(x => x.Desde)
            .ToList();
        var llevoEncima = traslados.Where(x => x.UsuarioId == usuarioId)
            .OrderBy(x => x.FechaRecogida)
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.FechaRecogida, Faltantes(x.EnvioId), null, Equipos(x.EnvioId), Semaforo(x.EnvioId), Horas(x.EnvioId)))
            .ToList();
        var deCompaneros = traslados.Where(x => x.UsuarioId != usuarioId)
            .OrderBy(x => x.FechaRecogida)
            .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.FechaRecogida, Faltantes(x.EnvioId), x.NombreUsuario, Equipos(x.EnvioId), Semaforo(x.EnvioId), Horas(x.EnvioId)))
            .ToList();

        // Un lote por token; lo entregado antes del despliegue no tiene, y va un lote por envío.
        var minutos = await MinutosCodigoAsync(ct);
        var ahora = Ahora();
        var lotes = porConfirmar
            .GroupBy(x => x.TokenEntrega is null ? (null, x.EnvioId) : (x.TokenEntrega, 0))
            .Select(g =>
            {
                var envios = g.OrderBy(x => x.FechaEntrega).ThenBy(x => x.NumeroEnvio)
                    .Select(x => new EnvioTramiteResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.FechaEntrega, Faltantes(x.EnvioId), null, Equipos(x.EnvioId), Semaforo(x.EnvioId), Horas(x.EnvioId)))
                    .ToList();
                // Misma cuenta que al renovar: el vencimiento guardado más próximo del lote.
                var vence = g.Key.Item1 is null ? null
                    : g.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntrega, x.FechaCodigoEntrega, minutos));
                var codigo = g.Key.Item1 is null ? null : g.Select(x => x.CodigoEntrega).FirstOrDefault(x => x is not null);
                // El código vivo solo lo ven quien recogió y quien entregó. Global ve el lote, pero no
                // su código: si lo leyera aquí podría confirmarlo él mismo como Tecnología sin que
                // Trámite lo mostrara. Para verlo lo pide al renovar, y eso queda registrado.
                var propio = g.Any(x => x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId);
                var vencido = vence is DateTime v && !VigenciaCodigo.Vigente(v, ahora);
                // QR de un solo uso: tomado por Tecnología, el código ya no se da (la pantalla deja de
                // dibujar el QR). El token se conserva para el dueño: es la clave del lote y la ruta
                // de renovar. La toma termina con la vigencia del código: vencido, se ignora.
                var toma = g.Key.Item1 is null || vencido ? null : g.FirstOrDefault(x => x.EscaneoEntregaPorUsuarioId is not null);
                return new LoteTramitePorConfirmarResponse(
                    propio ? g.Key.Item1 : null, propio && toma is null ? codigo : null,
                    vence,
                    vencido,
                    envios,
                    // Si por algo no se pudo resolver, quien lo recogió: nunca se cae la bandeja por el nombre.
                    entregadoPor.GetValueOrDefault(envios[0].EnvioId) ?? g.First(x => x.EnvioId == envios[0].EnvioId).NombreUsuario,
                    g.Key.Item1 is not null,
                    toma?.NombreEscaneoEntrega, toma?.FechaEscaneoEntrega);
            })
            // El que más lleva esperando a Tecnología, primero.
            .OrderBy(x => x.Envios.Min(e => e.Desde))
            .ToList();
        return Result<PendientesTramiteResponse>.Success(new PendientesTramiteResponse(porRecoger, llevoEncima, deCompaneros, lotes));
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
        var equiposDelLote = (await PorVerificar(ids)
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
            // Aunque Transportación los haya reportado todos como faltantes, el envío se recoge: no
            // hay equipos que verificar (la lista va vacía), pero el envío sigue hacia Tecnología.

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
        foreach (var pedido in request.Envios)
        {
            var envio = envios[pedido.EnvioId];
            var problemas = pedido.Equipos.Where(x => x.Resultado != ResultadoRecogidaEquipoEnum.Recibido).ToList();
            foreach (var equipo in problemas)
                db.Incidencias.Add(IncidenciaDeRecogida(envio.EnvioId, equipo, usuarioId, fecha));
            if (problemas.Count > 0)
            {
                var resumen = ResumenProblemasEquipo.Texto(problemas);
                registro.Registrar(envio.EnvioId, TiposEventoCustodia.FaltanteEnRecogida, usuarioId, fecha, dispositivo: ubicacion,
                    observaciones: $"{quienRecoge} encontró equipos con problema al recoger en Transportación: {resumen}.");
                db.Notificaciones.Add(AvisosDeCustodia.FaltanteEnRecogida(envio, resumen, fecha));
            }

            // Un faltante no detiene el envío, aunque falten todos: Trámite lo recoge igual y lo
            // lleva a Tecnología, que lo cierra con incidencia. La incidencia queda en el historial.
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
        return Result<RecogerResponse>.Success(new RecogerResponse(recogidos));
    }

    public async Task<Result<EntregaTramiteResponse>> EntregarAsync(
        EntregarTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaTramiteResponse> Fallo(string error, ErrorType tipo) => Result<EntregaTramiteResponse>.Failure(error, tipo);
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

        // Que Trámite diga que lo dejó no basta: cuenta cuando Tecnología lo confirma con su propia
        // sesión, leyendo este token (QR) o escribiendo este código. Uno por lote, como la sede.
        var fecha = Ahora();
        var token = Guid.NewGuid();
        var codigo = await CodigoLibreAsync(ct);
        // Nace con su vencimiento: un cambio posterior del parámetro no mueve el de este código.
        var vence = VigenciaCodigo.VenceEn(fecha, await MinutosCodigoAsync(ct));
        var ubicacion = dispositivo with { Latitud = request.Latitud ?? dispositivo.Latitud, Longitud = request.Longitud ?? dispositivo.Longitud };
        var observacion = ObservacionEntregaTramite.Propia(NombreUsuario());
        var entregados = new List<string>();
        foreach (var id in ids)
        {
            var paso = await AplicarEntregaAsync(envios[id], traslados[id], usuarioId, fecha, observacion, ubicacion, token, codigo, vence, ct);
            if (paso.IsFailure)
            {
                db.ChangeTracker.Clear();
                return Fallo(paso.Error!, paso.ErrorType);
            }
            entregados.Add(envios[id].NumeroEnvio);
        }

        var guardado = await GuardarEntregaAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaTramiteResponse>.Success(Respuesta(entregados, token, codigo, vence));
    }

    public async Task<Result<EntregaTramiteResponse>> EntregarEnNombreAsync(
        EntregarEnNombreRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaTramiteResponse> Fallo(string error, ErrorType tipo) => Result<EntregaTramiteResponse>.Failure(error, tipo);
        if (request is null) return Fallo("La solicitud de entrega no es válida.", ErrorType.Validation);
        var validacion = await validarEnNombre.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        if (await alcance.ResolverPerfilAsync(ct) is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo(SoloTramiteEntrega, ErrorType.Forbidden);

        var envios = await EnviosAsync([request.EnvioId], ct);
        envios.TryGetValue(request.EnvioId, out var envio);
        var traslado = await db.TrasladosTramite.FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId && x.Activo, ct);
        var motivo = MotivoParaNoEntregar(envio, traslado, "nadie de Trámite y Archivo lo lleva encima");
        if (motivo is not null)
            return Fallo(NoPuedeEntregarse(request.EnvioId, envio, traslado, motivo), ErrorType.Conflict);
        if (traslado!.UsuarioId == usuarioId)
            return Fallo("Usa «Entregué en Tecnología» para tus propios envíos.", ErrorType.Conflict);

        // Recortado, igual que lo mide el validador: cabe en la columna de 500.
        var porQue = request.Motivo.Trim();
        var fecha = Ahora();
        // Un lote de uno: su propio token, aunque quien entrega tenga otro lote por confirmar.
        var token = Guid.NewGuid();
        var codigo = await CodigoLibreAsync(ct);
        var vence = VigenciaCodigo.VenceEn(fecha, await MinutosCodigoAsync(ct));
        var observacion = ObservacionEntregaTramite.EnNombre(NombreUsuario(), traslado.NombreUsuario, porQue);
        var paso = await AplicarEntregaAsync(envio!, traslado, usuarioId, fecha, observacion, dispositivo, token, codigo, vence, ct);
        if (paso.IsFailure)
        {
            db.ChangeTracker.Clear();
            return Fallo(paso.Error!, paso.ErrorType);
        }
        traslado.EntregadoPorUsuarioId = usuarioId;
        traslado.MotivoEntregaEnNombre = porQue;
        var guardado = await GuardarEntregaAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaTramiteResponse>.Success(Respuesta([envio!.NumeroEnvio], token, codigo, vence));
    }

    public async Task<Result<EstadoEntregaQrResponse>> EstadoEntregaAsync(IReadOnlyList<int> envioIds, Guid? token = null, CancellationToken ct = default)
    {
        static Result<EstadoEntregaQrResponse> Fallo(string error, ErrorType tipo) => Result<EstadoEntregaQrResponse>.Failure(error, tipo);
        static Result<EstadoEntregaQrResponse> Estado(EstadoEntregaQrEnum estado, string? escaneadoPor = null, DateTime? fechaEscaneo = null,
            string? confirmadoPor = null, DateTime? fechaConfirmacion = null, bool reemplazado = false) =>
            Result<EstadoEntregaQrResponse>.Success(new EstadoEntregaQrResponse(estado, escaneadoPor, fechaEscaneo, confirmadoPor, fechaConfirmacion, reemplazado));
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var ids = (envioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Fallo("Indica al menos un envío.", ErrorType.Validation);

        // El último traslado de cada envío dice de quién es: el token se borra al confirmar, así
        // que se pregunta por los envíos. De lo que no es suyo no se dice nada (salvo a Global, que
        // puede renovar el código de cualquiera).
        var ultimos = (await db.TrasladosTramite.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId))
                .Select(x => new
                {
                    x.TrasladoTramiteId,
                    x.EnvioId,
                    x.UsuarioId,
                    x.EntregadoPorUsuarioId,
                    x.Activo,
                    Estado = x.Envio.EstadoEnvio.Codigo,
                    x.TokenEntrega,
                    x.EscaneoEntregaPorUsuarioId,
                    x.NombreEscaneoEntrega,
                    x.FechaEscaneoEntrega,
                    x.FechaCodigoEntrega,
                    x.VenceCodigoEntrega
                })
                .ToListAsync(ct))
            .GroupBy(x => x.EnvioId)
            .Select(g => g.MaxBy(x => x.TrasladoTramiteId)!)
            .ToList();
        const string NoEsTuya = "La entrega no existe o no está a tu cargo.";
        if (ultimos.Count != ids.Count) return Fallo(NoEsTuya, ErrorType.NotFound);
        if (ultimos.Any(x => x.UsuarioId != usuarioId && x.EntregadoPorUsuarioId != usuarioId)
            && await alcance.ResolverPerfilAsync(ct) != PerfilAlcance.Global)
            return Fallo(NoEsTuya, ErrorType.NotFound);

        var pendientes = ultimos.Where(x => x.Activo && x.Estado == EstadoEnvioCodigos.EntregadoATecnologia).ToList();
        if (pendientes.Count == 0)
        {
            // Quién confirmó: el último RECEPCION_TECNOLOGIA_TRAMITE de esos envíos.
            var confirmo = await db.EventosCustodia.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite)
                .OrderByDescending(x => x.Fecha)
                .Select(x => new { x.UsuarioId, x.Observaciones, x.Fecha })
                .FirstOrDefaultAsync(ct);
            return confirmo is null
                ? Estado(EstadoEntregaQrEnum.Confirmado)
                : Estado(EstadoEntregaQrEnum.Confirmado, confirmadoPor:
                    await RecepcionTramiteService.QuienConfirmoAsync(db, confirmo.UsuarioId, confirmo.Observaciones, ct),
                    fechaConfirmacion: confirmo.Fecha);
        }

        // La pantalla preguntó con el token de su código y el lote ya tiene otro: alguien generó otro
        // código (o liberó la toma). El que muestra ya no sirve; tiene que pedir el vigente.
        var reemplazado = token is Guid mostrado && pendientes.Any(x => x.TokenEntrega != mostrado);

        // La toma termina con la vigencia del código: vencido (o sin token, de antes del QR), se ve
        // Vencido aunque alguien lo tomara.
        var minutos = await MinutosCodigoAsync(ct);
        var vence = pendientes.Any(x => x.TokenEntrega is null) ? null
            : pendientes.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntrega, x.FechaCodigoEntrega, minutos));
        if (!VigenciaCodigo.Vigente(vence, Ahora())) return Estado(EstadoEntregaQrEnum.Vencido, reemplazado: reemplazado);

        var toma = pendientes.FirstOrDefault(x => x.EscaneoEntregaPorUsuarioId is not null);
        return toma is null
            ? Estado(EstadoEntregaQrEnum.Esperando, reemplazado: reemplazado)
            : Estado(EstadoEntregaQrEnum.Escaneado, toma.NombreEscaneoEntrega, toma.FechaEscaneoEntrega, reemplazado: reemplazado);
    }

    public async Task<Result<EntregaTramiteResponse>> RenovarEntregaAsync(Guid token, bool liberar, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<EntregaTramiteResponse>.Failure(SinUsuario, ErrorType.Unauthorized);
        var lote = await PorConfirmarQuery().Where(x => x.TokenEntrega == token).ToListAsync(ct);
        return await RenovarLoteAsync(lote, usuarioId, liberar, ct);
    }

    public async Task<Result<EntregaTramiteResponse>> RenovarEntregaPorEnvioAsync(int envioId, bool liberar = false, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<EntregaTramiteResponse>.Failure(SinUsuario, ErrorType.Unauthorized);
        var traslado = await PorConfirmarQuery().FirstOrDefaultAsync(x => x.EnvioId == envioId, ct);
        // Si ya tiene token, es parte de un lote: se renueva el lote entero, como si se pidiera por token.
        List<TrasladoTramite> lote = traslado?.TokenEntrega is Guid token
            ? await PorConfirmarQuery().Where(x => x.TokenEntrega == token).ToListAsync(ct)
            : traslado is null ? [] : [traslado];
        // Las mismas reglas que por token: el superadministrador ve los lotes ajenos sin token y
        // libera por aquí. Sin liberar, un lote tomado sigue respondiendo Conflict.
        return await RenovarLoteAsync(lote, usuarioId, liberar, ct);
    }

    /// <summary>
    /// Mismas reglas que <c>ChoferService.RenovarEntregaSedeAsync</c>: si el código sigue vigente
    /// se devuelve el mismo (dos toques no invalidan el QR que ya se mostró); si venció o no había,
    /// se generan otros para todo el lote. Tomado por Tecnología (QR de un solo uso): sin
    /// <paramref name="liberar"/>, Conflict; con él, siempre uno nuevo, la toma borrada y ESCANEO_LIBERADO.
    /// </summary>
    private async Task<Result<EntregaTramiteResponse>> RenovarLoteAsync(List<TrasladoTramite> lote, Guid usuarioId, bool liberar, CancellationToken ct)
    {
        static Result<EntregaTramiteResponse> Fallo(string error, ErrorType tipo) => Result<EntregaTramiteResponse>.Failure(error, tipo);
        if (lote.Count == 0) return Fallo("Esta entrega ya no está por confirmar.", ErrorType.NotFound);
        // Quien recogió o quien entregó en su nombre: son los que están frente a soporte técnico.
        // También Global (superadministrador): sin el código Tecnología no lo recibe, y si quien
        // entregó no puede refrescarlo, alguien tiene que poder.
        var propio = lote.Any(x => x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId);
        if (!propio && await alcance.ResolverPerfilAsync(ct) != PerfilAlcance.Global)
            return Fallo("Solo quien entregó puede volver a mostrar este código.", ErrorType.Forbidden);

        var numeros = lote.Select(x => x.Envio.NumeroEnvio).Order().ToList();
        var minutos = await MinutosCodigoAsync(ct);
        var ahora = Ahora();
        // Tomado por Tecnología: solo se suelta pidiéndolo (el botón "Generar otro código", tras
        // confirmar). Un "Mostrar código" que llegue justo después del escaneo no la suelta ni da
        // el código. Una toma de un código ya vencido terminó sola: se renueva como cualquier lote vencido.
        var toma = lote.FirstOrDefault(x => RecepcionTramiteService.TomaVigente(x, minutos, ahora));
        if (toma is not null && !liberar)
            return Fallo(EscaneoQr.YaLoEstaRecibiendo(RecepcionTramiteService.NombreToma(toma)), ErrorType.Conflict);
        // El vencimiento guardado más próximo del lote (los de antes de guardarlo, con el valor vigente).
        // Si todavía sirve y nadie lo tomó, el mismo. Con toma, siempre uno nuevo: el que vio quien
        // lo tomó deja de servirle.
        if (toma is null && lote[0].TokenEntrega is Guid actual && lote[0].CodigoEntrega is string vigente
            && lote.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntrega, x.FechaCodigoEntrega, minutos)) is DateTime vence
            && VigenciaCodigo.Vigente(vence, ahora))
        {
            if (!propio)
            {
                // El superadministrador vio un código ajeno: queda a su nombre, y con eso
                // RecepcionTramiteService le impide confirmar esta entrega como Tecnología.
                RegistrarCodigoMostrado(lote, usuarioId, ahora, "mostrado");
                var anotado = await GuardarEntregaAsync(ct);
                if (anotado.IsFailure) return Fallo(anotado.Error!, anotado.ErrorType);
            }
            return Result<EntregaTramiteResponse>.Success(
                new EntregaTramiteResponse(lote.Count, numeros, actual, vigente, vence));
        }

        // Solo vuelve a empezar la vigencia del código. FechaEntrega no se toca: dice cuándo Trámite
        // lo dejó de verdad, y de ella cuelgan su historial y la alerta de "sin confirmar".
        var nuevoToken = Guid.NewGuid();
        var nuevoCodigo = await CodigoLibreAsync(ct);
        // El nuevo vale lo que diga el parámetro hoy.
        var nuevoVence = VigenciaCodigo.VenceEn(ahora, minutos);
        // El nombre antes de borrar la toma (es uno de los traslados del lote).
        var liberado = toma is null ? null
            : $"{NombreUsuario()} generó otro código; {RecepcionTramiteService.NombreToma(toma)} ya no puede confirmar.";
        foreach (var traslado in lote)
        {
            traslado.TokenEntrega = nuevoToken;
            traslado.CodigoEntrega = nuevoCodigo;
            traslado.FechaCodigoEntrega = ahora;
            traslado.VenceCodigoEntrega = nuevoVence;
            // También la toma vencida que hubiera quedado: con el código nuevo volvería a contar.
            RecepcionTramiteService.BorrarToma(traslado);
            if (liberado is not null)
                registro.Registrar(traslado.EnvioId, TiposEventoCustodia.EscaneoLiberado, usuarioId, ahora, observaciones: liberado);
        }
        // El superadministrador que genera uno ajeno (también al liberar) lo vio: queda a su nombre.
        if (!propio) RegistrarCodigoMostrado(lote, usuarioId, ahora, "generado");
        var guardado = await GuardarEntregaAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaTramiteResponse>.Success(
            new EntregaTramiteResponse(lote.Count, numeros, nuevoToken, nuevoCodigo, nuevoVence));
    }

    /// <summary>
    /// CODIGO_REGENERADO en cada envío del lote, a nombre de quien vio el código sin haberlo
    /// recogido ni entregado. Así queda quién lo tuvo, y que esa persona no puede confirmarlo.
    /// </summary>
    private void RegistrarCodigoMostrado(List<TrasladoTramite> lote, Guid usuarioId, DateTime fecha, string como)
    {
        var observacion = $"Código de entrega {como} por {NombreUsuario()} (superadministrador).";
        foreach (var traslado in lote)
            registro.Registrar(traslado.EnvioId, TiposEventoCustodia.CodigoRegenerado, usuarioId, fecha, observaciones: observacion);
    }

    /// <summary>
    /// MIN_VENCIMIENTO_CODIGO_TECNOLOGIA: cuánto vale el QR o código que Trámite muestra en
    /// Tecnología. El mismo que usa Tecnología al leerlo (RecepcionTramiteService).
    /// </summary>
    private Task<int> MinutosCodigoAsync(CancellationToken ct) =>
        VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, ct);

    /// <summary>
    /// Lo que Trámite entregó y Tecnología todavía no confirma: traslado activo, con fecha de
    /// entrega, y el envío sigue en ENTREGADO_TECNOLOGIA. Con seguimiento: renovar lo modifica.
    /// </summary>
    private IQueryable<TrasladoTramite> PorConfirmarQuery() => db.TrasladosTramite
        .Include(x => x.Envio)
        .Where(x => x.Activo && x.FechaEntrega != null
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia);

    private static EntregaTramiteResponse Respuesta(List<string> numeros, Guid token, string codigo, DateTime vence) =>
        new(numeros.Count, numeros, token, codigo, vence);

    /// <summary>
    /// Un código que no usa ningún traslado activo: es lo que soporte técnico busca, así que dos
    /// lotes por confirmar no pueden compartirlo (como <see cref="CodigoEntregaSede.NuevoUnicoAsync"/>
    /// con las asignaciones del chofer). Los de traslados ya cerrados se pueden repetir.
    /// </summary>
    private async Task<string> CodigoLibreAsync(CancellationToken ct)
    {
        for (var intento = 0; intento < IntentosCodigo; intento++)
        {
            var codigo = CodigoEntregaSede.Nuevo();
            if (!await db.TrasladosTramite.AnyAsync(x => x.Activo && x.CodigoEntrega == codigo, ct)) return codigo;
        }
        throw new InvalidOperationException("No fue posible generar un código de entrega libre.");
    }

    public async Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(
        DateOnly? desde, DateOnly? hasta, Guid? usuarioId = null, CancellationToken ct = default)
    {
        static Result<HistorialTramiteResponse> Fallo(string error, ErrorType tipo) => Result<HistorialTramiteResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid propio) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.TramiteArchivo or PerfilAlcance.Global))
            return Fallo("Solo Trámite y Archivo puede consultar su historial de traslados.", ErrorType.Forbidden);

        // Global supervisa: lo de todos, o lo del usuario que elija (no el suyo, que no tiene).
        // Trámite ve solo lo suyo.
        Guid? quien;
        if (perfil == PerfilAlcance.Global) quien = usuarioId;
        else if (usuarioId is Guid otro && otro != propio) return Fallo("Solo puedes consultar tu propio historial.", ErrorType.Forbidden);
        else quien = propio;

        // El día se cuenta en hora local, no en UTC, igual que el historial del chofer.
        var hoy = DateOnly.FromDateTime(Ahora().Add(DesfaseRepublicaDominicana));
        var ultimo = hasta ?? hoy;
        // Sin fechas, los últimos DIAS_HISTORIAL_POR_DEFECTO días (Configuración → Límites de operación).
        var diasPorDefecto = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto,
            ParametrosSistemaPorOmision.DiasHistorialPorDefecto, ct);
        var primero = desde ?? ultimo.AddDays(-(diasPorDefecto - 1));
        if (primero > ultimo) return Fallo("La fecha inicial no puede ser posterior a la final.", ErrorType.Validation);
        if (ultimo.DayNumber - primero.DayNumber + 1 > DiasHistorialMaximo)
            return Fallo($"El historial se consulta por un máximo de {DiasHistorialMaximo} días.", ErrorType.Validation);
        var inicio = primero.ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;
        var fin = ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;

        // Dos consultas, una por fecha, en vez de un OR entre FechaRecogida y FechaEntrega: con el OR
        // la base recorre la tabla —lo que pesa cuando Global ve a todos—; así cada una usa su índice.
        // Lo que recogió el usuario es suyo.
        var recogidas = db.TrasladosTramite.AsNoTracking().Where(x => x.FechaRecogida >= inicio && x.FechaRecogida < fin);
        if (quien is Guid recogio) recogidas = recogidas.Where(x => x.UsuarioId == recogio);
        var filasRecogidas = await recogidas
            .Select(x => new
            {
                x.NombreUsuario,
                x.FechaRecogida,
                x.Envio.NumeroEnvio,
                Filial = x.Envio.UbicacionOrigen.Nombre,
                Equipos = x.Envio.Equipos.Count
            })
            .ToListAsync(ct);

        // Lo que entregó él mismo y lo que entregó en nombre de otro. Lo que un compañero entregó en su
        // nombre no es suyo: al dueño le queda la recogida.
        var entregas = db.TrasladosTramite.AsNoTracking().Where(x => x.FechaEntrega >= inicio && x.FechaEntrega < fin);
        if (quien is Guid entrego)
            entregas = entregas.Where(x => x.EntregadoPorUsuarioId == entrego || (x.EntregadoPorUsuarioId == null && x.UsuarioId == entrego));
        var filasEntregas = await entregas
            .Select(x => new
            {
                x.NombreUsuario,
                x.EntregadoPorUsuarioId,
                FechaEntrega = x.FechaEntrega!.Value,
                x.Envio.NumeroEnvio,
                Filial = x.Envio.UbicacionOrigen.Nombre,
                Equipos = x.Envio.Equipos.Count
            })
            .ToListAsync(ct);

        // El traslado guarda el nombre de su dueño, no el de quien entregó en su nombre.
        var entregadores = filasEntregas.Where(x => x.EntregadoPorUsuarioId is not null)
            .Select(x => x.EntregadoPorUsuarioId!.Value).Distinct().ToList();
        var nombres = await NombresAsync(entregadores, ct);

        var movimientos = filasRecogidas
            .Select(f => new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionRecogido, f.FechaRecogida, f.Equipos, f.NombreUsuario))
            .Concat(filasEntregas.Select(f => f.EntregadoPorUsuarioId is Guid otro
                ? new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionEntregadoEnNombre, f.FechaEntrega, f.Equipos,
                    nombres.GetValueOrDefault(otro, "Otro usuario"))
                : new MovimientoTramite(f.NumeroEnvio, f.Filial, AccionEntregado, f.FechaEntrega, f.Equipos, f.NombreUsuario)));

        var dias = movimientos
            .GroupBy(x => DateOnly.FromDateTime(x.Fecha.Add(DesfaseRepublicaDominicana)))
            .OrderByDescending(x => x.Key)
            .Select(x => new DiaHistorialTramite(x.Key, [.. x.OrderByDescending(m => m.Fecha)]))
            .ToList();
        return Result<HistorialTramiteResponse>.Success(new HistorialTramiteResponse(dias));
    }

    public async Task<Result<IReadOnlyList<UsuarioDelHistorialTramite>>> ListarUsuariosDelHistorialAsync(CancellationToken ct = default)
    {
        static Result<IReadOnlyList<UsuarioDelHistorialTramite>> Fallo(string error, ErrorType tipo) =>
            Result<IReadOnlyList<UsuarioDelHistorialTramite>>.Failure(error, tipo);
        if (usuario.UserId is null) return Fallo(SinUsuario, ErrorType.Unauthorized);
        if (await alcance.ResolverPerfilAsync(ct) != PerfilAlcance.Global)
            return Fallo("Solo el superadministrador filtra el historial por usuario.", ErrorType.Forbidden);

        // Quienes recogieron alguna vez: todo el que tiene historial recogió algo (entregar en nombre
        // de otro lo hace alguien de Trámite, que también recoge). Agrupado en la base, no traído entero.
        var usuarios = await db.TrasladosTramite.AsNoTracking()
            .GroupBy(x => x.UsuarioId)
            .Select(g => new { UsuarioId = g.Key, Nombre = g.Max(x => x.NombreUsuario) })
            .ToListAsync(ct);
        return Result<IReadOnlyList<UsuarioDelHistorialTramite>>.Success(
            [.. usuarios.Select(x => new UsuarioDelHistorialTramite(x.UsuarioId, x.Nombre ?? "Sin nombre"))
                .OrderBy(x => x.Nombre, StringComparer.CurrentCultureIgnoreCase)]);
    }

    /// <summary>
    /// Nombre de cada usuario: el de sus propios traslados y, si no tiene, el de AuthManager. Sin
    /// consulta si no hay a quién buscar.
    /// </summary>
    private async Task<Dictionary<Guid, string>> NombresAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var propios = await db.TrasladosTramite.AsNoTracking()
            .Where(x => ids.Contains(x.UsuarioId))
            .GroupBy(x => x.UsuarioId)
            .Select(g => new { g.Key, Nombre = g.Max(x => x.NombreUsuario) })
            .ToListAsync(ct);
        var nombres = propios.Where(x => x.Nombre is not null).ToDictionary(x => x.Key, x => x.Nombre!);
        var faltan = ids.Where(x => !nombres.ContainsKey(x)).ToList();
        if (faltan.Count == 0) return nombres;
        foreach (var u in await db.UsuariosReferencia.AsNoTracking()
                     .Where(x => faltan.Contains(x.UsuarioExternoId))
                     .Select(x => new { x.UsuarioExternoId, x.NombreCompleto })
                     .ToListAsync(ct))
            nombres[u.UsuarioExternoId] = u.NombreCompleto;
        return nombres;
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
        string observacion, DatosDispositivo dispositivo, Guid token, string codigo, DateTime vence, CancellationToken ct)
    {
        var paso = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EntregadoATecnologia, usuarioId, fecha, observacion, ct);
        if (paso.IsFailure) return paso;
        traslado.FechaEntrega = fecha;
        traslado.TokenEntrega = token;
        traslado.CodigoEntrega = codigo;
        traslado.FechaCodigoEntrega = fecha;
        traslado.VenceCodigoEntrega = vence;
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

    /// <summary>
    /// Los equipos que Trámite tiene que verificar y llevar: los que ya quedaron reportados como
    /// faltantes (en la sede, al recibir del chofer, o en un tramo anterior) no se le piden ni se le
    /// muestran, como al chofer y a Transportación: no los tiene nadie y la pérdida no es de su tramo.
    /// </summary>
    private IQueryable<EnvioEquipo> PorVerificar(List<int> envioIds) => db.EnvioEquipos.AsNoTracking()
        .Where(x => envioIds.Contains(x.EnvioId)
            && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante));

    /// <summary>Hacia Tecnología por transporte institucional: el único tramo en el que actúa Trámite.</summary>
    private static bool EsDelTramo(Envio envio) =>
        envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
        && envio.Transporte?.TipoTransporte?.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional;

    /// <remarks>
    /// Ligada al equipo y no al tramo: CK_Incidencias_UnSoloAlcance no admite las dos cosas.
    /// El comentario se guarda recortado, igual que lo mide el validador.
    /// </remarks>
    private static Incidencia IncidenciaDeRecogida(int envioId, EquipoRecogidoRequest equipo, Guid usuarioId, DateTime fecha)
    {
        var comentario = equipo.Comentario!.Trim();
        // INCOMPLETO y no FALTANTE: FALTANTE marca el equipo como ausente en todo el sistema (la
        // recepción, el chofer, lo que se le pide a Trámite), y este sí viaja.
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
