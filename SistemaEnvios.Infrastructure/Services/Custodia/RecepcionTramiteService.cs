using FluentValidation;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Soporte técnico confirma lo que Trámite y Archivo dice haber dejado en Tecnología: lo ve en su
/// bandeja, o lo abre leyendo el QR que Trámite tiene en su teléfono o escribiendo su código corto.
/// Mientras no confirme, el envío sigue en ENTREGADO_TECNOLOGIA ("por confirmar") y el traslado, activo.
/// </summary>
public sealed class RecepcionTramiteService(
    SistemaEnviosDbContext db,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj,
    RegistroCustodia registro,
    ICasoEquipoService casos,
    IValidator<RecibirDeTramiteRequest> validarRecepcion,
    IOptions<RecepcionTramiteOpciones> opciones,
    ILogger<RecepcionTramiteService> log) : IRecepcionTramiteService
{
    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";
    private const string SoloTecnologia = "Solo Tecnología puede recibir lo que entrega Trámite y Archivo.";
    private const string SinLote = "No hay ninguna entrega por confirmar con ese código.";
    private const string CodigoAmbiguo = "Ese código coincide con más de una entrega: escanea el QR.";
    private const string OtroDeTramite = "otra persona de Trámite y Archivo";
    private const string EntregaPropia = "No puedes confirmar una entrega tuya.";
    private const string CodigoMostradoPorTi = "No puedes confirmar un código que mostraste o generaste tú.";
    private const string CodigoVencido = "El código venció: pídele a Trámite y Archivo que genere uno nuevo.";
    private const string FaltanEquipos = "faltan equipos por verificar";
    private const string EquiposNoCoinciden = "los equipos indicados no son los del envío";
    private const string NoLlegoFaltante = "No llegó: se reportó como faltante en el camino.";
    private const string CambioAlGuardar = "Los envíos cambiaron mientras guardabas. Actualiza para ver cómo quedaron e intenta de nuevo.";
    private const string PrefijoObservacion = "Recibido en Tecnología por ";
    private const int LargoNombre = 200;
    /// <summary>Quien "entregó" un envío de Trámite que quedó sin traslado: no se sabe quién.</summary>
    private const string SinTrasladoEntregadoPor = "Trámite y Archivo";

    /// <summary>
    /// Lo que responden los caminos viejos de recepción (individual, lote) ante un envío de Trámite.
    /// </summary>
    internal const string RecibirloEnRecibirDeTramite = "Este envío lo entregó Trámite y Archivo: recíbelo en «Recibir de Trámite».";

    /// <summary>
    /// Sin código solo se recibe lo que quedó sin traslado (huérfano). Lo que Trámite y Archivo
    /// lleva, trajo sin marcar o entregó con un código ya vencido se prueba con su QR o su código:
    /// si venció, lo generan de nuevo quien entregó, el dueño del traslado o Global.
    /// </summary>
    public static string LoTieneTramite(string numeroEnvio) =>
        $"El envío {numeroEnvio} lo tiene Trámite y Archivo: recíbelo con su QR o su código. Si venció, pídele que lo genere de nuevo.";

    /// <summary>
    /// Envío de Trámite pendiente de confirmar: institucional hacia Tecnología que Trámite y Archivo
    /// entregó (ENTREGADO_TECNOLOGIA) o trajo sin marcar la entrega (RECIBIDO_TRAMITE_ARCHIVO). Solo
    /// se recibe por aquí —con QR o código; desde la PC con motivo solo si quedó sin traslado—; los
    /// demás caminos lo rechazan, para que no quede una puerta trasera. Una sola definición, usada por todos.
    /// </summary>
    public static bool EsDeTramite(DireccionEnvioEnum direccion, string codigoEstado, EstrategiaTransporteEnum? estrategia) =>
        direccion == DireccionEnvioEnum.HaciaTecnologia
        && estrategia == EstrategiaTransporteEnum.TransportacionInstitucional
        && codigoEstado is EstadoEnvioCodigos.EntregadoATecnologia or EstadoEnvioCodigos.RecibidoPorTramiteArchivo;

    public async Task<Result<RecibirDeTramiteResponse>> RecibirAsync(
        RecibirDeTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<RecibirDeTramiteResponse> Fallo(string error, ErrorType tipo) => Result<RecibirDeTramiteResponse>.Failure(error, tipo);
        // El validador no revisa los elementos nulos de las listas: aquí no se lanza, se rechaza.
        if (request?.Envios is null || request.Envios.Any(x => x?.Equipos is null || x.Equipos.Any(e => e is null)))
            return Fallo("La solicitud de recepción no es válida.", ErrorType.Validation);
        var validacion = await validarRecepcion.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure) return Fallo(permitido.Error!, permitido.ErrorType);

        var ids = request.Envios.Select(x => x.EnvioId).ToList();
        var envios = await db.Envios
            .Include(x => x.EstadoEnvio)
            .Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // Quien lleva cada envío: su traslado activo (la base admite uno solo por envío).
        var traslados = await db.TrasladosTramite
            .Where(x => ids.Contains(x.EnvioId) && x.Activo)
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // Los de Trámite que quedaron sin traslado activo (huérfanos): solo desde la PC con motivo.
        var sinTraslado = await SinTrasladoAsync(envios.Values.Where(x => !traslados.ContainsKey(x.EnvioId)), ct);

        // Sin código solo lo que quedó sin traslado: lo que Trámite lleva, trajo sin marcar o
        // entregó con un código ya vencido se prueba con su QR o su código (si venció, Trámite lo
        // genera de nuevo). Así nadie lo da por recibido sin que Trámite lo muestre. Va antes que
        // cualquier otra revisión: sea quien sea quien lo pida, la respuesta es la misma.
        if (request.Via == ViaRecepcionTramiteEnum.SinQr)
        {
            var conTraslado = request.Envios
                .Select(x => envios.GetValueOrDefault(x.EnvioId))
                .FirstOrDefault(x => x is not null && traslados.ContainsKey(x.EnvioId) && PorConfirmarEn(x, traslados, sinTraslado));
            if (conTraslado is not null) return Fallo(LoTieneTramite(conTraslado.NumeroEnvio), ErrorType.Validation);
        }

        // Con QR o código, el lote entero de esa entrega (aunque no se pidan todos sus envíos).
        Guid? tokenDelLote = null;
        List<LoteEntrega> lote = [];
        if (request.Via == ViaRecepcionTramiteEnum.Qr)
        {
            tokenDelLote = request.Token;
            lote = await LoteEntregaAsync(PorConfirmar().Where(x => x.TokenEntrega == request.Token), ct);
        }
        else if (request.Via == ViaRecepcionTramiteEnum.Codigo)
        {
            var codigo = Normalizar(request.Codigo);
            lote = codigo.Length == 0 ? [] : await LoteEntregaAsync(PorConfirmar().Where(x => x.CodigoEntrega == codigo), ct);
            if (lote.Select(x => x.Token).Distinct().Count() > 1) return Fallo(CodigoAmbiguo, ErrorType.Conflict);
            tokenDelLote = lote.Select(x => x.Token).FirstOrDefault();
        }

        // Nadie se confirma a sí mismo: ni quien entregó ni el dueño del traslado, aunque tengan
        // un usuario de Tecnología o Global. Solo en Development se puede apagar, para probar con
        // un único usuario (RecepcionTramiteOpciones).
        if (!opciones.Value.PermitirConfirmarEntregaPropia
            && (traslados.Values.Any(x => x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId)
                || lote.Any(x => x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId)))
            return Fallo(EntregaPropia, ErrorType.Forbidden);
        // Tampoco quien vio el código sin ser de Trámite (el superadministrador al renovarlo): si
        // pudiera confirmarlo, recibiría como Tecnología algo que Trámite nunca le mostró. Cuenta lo
        // que vio desde que se generó el código vigente del lote; uno nuevo de Trámite lo libera.
        if (!opciones.Value.PermitirConfirmarEntregaPropia && lote.Count > 0
            && await VioElCodigoAsync(lote, usuarioId, ct))
            return Fallo(CodigoMostradoPorTi, ErrorType.Forbidden);

        var confirmaciones = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .ToListAsync(ct);

        // Un QR o un código que no es de ninguna entrega por confirmar: no hay nada que confirmar
        // con él. Salvo que otro de soporte ya lo confirmara: entonces se dice quién.
        if (request.Via != ViaRecepcionTramiteEnum.SinQr && lote.Count == 0)
        {
            foreach (var id in ids)
            {
                var confirmo = confirmaciones.Where(x => x.EnvioId == id).MaxBy(x => x.Fecha);
                if (confirmo is not null && envios.TryGetValue(id, out var envio) && !PorConfirmarEn(envio, traslados, sinTraslado))
                    return Fallo(YaLoConfirmo(envio.NumeroEnvio, await QuienConfirmoAsync(confirmo, ct)), ErrorType.Conflict);
            }
            return Fallo(SinLote, ErrorType.NotFound);
        }
        if (lote.Count > 0)
        {
            // El vencimiento que el código guardó al generarse (las filas de antes, con el valor vigente).
            var minutos = await MinutosCodigoAsync(ct);
            var vigente = VigenciaCodigo.Vigente(lote.Min(x => VigenciaCodigo.Vence(x.Vence, x.Desde, minutos)), Ahora());
            // QR de un solo uso: si otra persona tomó el lote, solo ella lo confirma. La toma termina
            // con la vigencia del código: vencido, cuenta como sin tomar (y abajo se rechaza igual).
            var ajena = vigente ? lote.FirstOrDefault(x => x.TomadoPor is Guid quien && quien != usuarioId) : null;
            if (ajena is not null) return Fallo(EscaneoQr.YaLoEstaRecibiendo(NombreToma(ajena.NombreToma)), ErrorType.Conflict);
            if (!vigente) return Fallo(CodigoVencido, ErrorType.Conflict);
        }

        var porVerificar = (await PorVerificar(ids).Select(x => new { x.EnvioId, x.EnvioEquipoId }).ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);

        // Todo o nada: se revisa el lote entero antes de tocar nada, y el mensaje dice cuál falló.
        foreach (var pedido in request.Envios)
        {
            envios.TryGetValue(pedido.EnvioId, out var envio);
            traslados.TryGetValue(pedido.EnvioId, out var traslado);
            var nombre = envio?.NumeroEnvio ?? $"#{pedido.EnvioId}";

            if (envio is null || !PorConfirmarEn(envio, traslados, sinTraslado))
            {
                // Otro de soporte se adelantó: se dice quién, no solo "ya no está por confirmar".
                var confirmo = confirmaciones.Where(x => x.EnvioId == pedido.EnvioId).MaxBy(x => x.Fecha);
                return confirmo is not null
                    ? Fallo(YaLoConfirmo(nombre, await QuienConfirmoAsync(confirmo, ct)), ErrorType.Conflict)
                    : Fallo($"El envío {nombre} ya no está por confirmar.", ErrorType.Conflict);
            }
            // Con QR o código solo se reciben los envíos de esa entrega; lo que Trámite trajo sin
            // marcar no tiene código todavía (primero tiene que pulsar "Entregué").
            if (request.Via != ViaRecepcionTramiteEnum.SinQr
                && (envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EntregadoATecnologia || traslado?.TokenEntrega != tokenDelLote))
                return Fallo($"El envío {nombre} no es de esta entrega.", ErrorType.Validation);

            // Lo ya reportado como faltante no lo tiene nadie, y lo ya verificado en una recepción
            // abierta de antes no se repite: ninguno de los dos se pide.
            var delEnvio = porVerificar[envio.EnvioId].ToHashSet();
            var pedidos = pedido.Equipos.Select(x => x.EnvioEquipoId).ToList();
            if (pedidos.Any(x => !delEnvio.Contains(x)) || pedidos.Distinct().Count() != pedidos.Count)
                return Fallo($"El envío {nombre}: {EquiposNoCoinciden}.", ErrorType.Validation);
            if (pedidos.Count != delEnvio.Count)
                return Fallo($"El envío {nombre}: {FaltanEquipos}.", ErrorType.Validation);
        }

        var fecha = Ahora();
        var quienRecibe = NombreUsuario();
        var ubicacion = dispositivo with { Latitud = request.Latitud ?? dispositivo.Latitud, Longitud = request.Longitud ?? dispositivo.Longitud };
        // Recortado, igual que lo mide el validador: cabe en la observación y en el evento.
        var porQue = request.Motivo?.Trim();
        var observacion = PrefijoObservacion + quienRecibe + request.Via switch
        {
            ViaRecepcionTramiteEnum.Qr => " (con QR).",
            ViaRecepcionTramiteEnum.Codigo => " (con código).",
            _ => $" (sin el código de Trámite: {porQue})."
        };
        // Quien estuvo frente a soporte por cada envío, con el nombre que tenía al entregar.
        var quienEntrego = await QuienEntregoAsync(
            await FilasAsync(db.TrasladosTramite.AsNoTracking().Where(x => ids.Contains(x.EnvioId) && x.Activo), ct), ct);
        var faltantesPrevios = (await db.EnvioEquipos.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId)
                    && db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
                .Select(x => new { x.EnvioId, x.EnvioEquipoId })
                .ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);
        // Antes de la transacción, que agrega incidencias: lo que el equipo ya traía, comprobado.
        var conocidos = await ProblemasConocidosAsync(request, ct);

        var recibidos = new List<string>();
        try
        {
            // Por envío hay que guardar antes de cerrar: el cierre lee de la base (si quedó con
            // incidencia, qué equipos no llegaron, el traslado) y la recepción nueva aún no tiene
            // id. Todo el lote va en una transacción: si uno falla, ninguno queda recibido.
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                foreach (var pedido in request.Envios)
                {
                    var envio = envios[pedido.EnvioId];
                    // Sin traslado activo (huérfano, vía SinQr): no hay entrega de Trámite que anotar
                    // ni QR que limpiar, y no se inventan. Con QR o código, la entrega ya está
                    // declarada (FechaEntrega): solo se confirma.
                    var traslado = traslados.GetValueOrDefault(pedido.EnvioId);
                    var entrego = quienEntrego.GetValueOrDefault(envio.EnvioId) ?? traslado?.NombreUsuario ?? SinTrasladoEntregadoPor;
                    var recepcion = await RecepcionAbiertaAsync(envio, usuarioId, fecha, ct);
                    VerificarEquipos(recepcion, pedido, faltantesPrevios[envio.EnvioId], conocidos, usuarioId, fecha);

                    // Lo que ya venía mal de un tramo anterior, confirmado sin cambios, no es culpa
                    // de Trámite: entra con incidencia (la que ya tenía), sin otra ni aviso.
                    var problemas = pedido.Equipos
                        .Where(x => x.Resultado != ResultadoRecogidaEquipoEnum.Recibido && !conocidos.ContainsKey(x.EnvioEquipoId))
                        .ToList();
                    foreach (var equipo in problemas)
                        db.Incidencias.Add(IncidenciaDeRecepcion(envio.EnvioId, equipo, entrego, usuarioId, fecha));
                    if (problemas.Count > 0)
                        db.Notificaciones.Add(AvisosDeCustodia.ProblemaEnTecnologia(envio, entrego, ResumenProblemasEquipo.Texto(problemas), fecha));

                    // Se toca el envío: otra confirmación a la vez cambia su RowVersion y choca al guardar.
                    envio.FechaModificacion = fecha;
                    envio.UsuarioModificacionId = usuarioId;
                    await db.SaveChangesAsync(ct);

                    var cierre = await Recepciones.CierreRecepcion.AplicarAsync(db, recepcion, usuarioId, fecha, observacion, casos, ct);
                    if (cierre.IsFailure)
                        throw new OperacionRevertida(Result.Failure($"El envío {envio.NumeroEnvio}: {cierre.Error}", cierre.ErrorType));
                    registro.Registrar(envio.EnvioId, TiposEventoCustodia.RecepcionTecnologiaTramite, usuarioId, fecha,
                        dispositivo: ubicacion, observaciones: observacion);
                    // El QR y el código ya no sirven: la entrega quedó confirmada. La toma, tampoco.
                    if (traslado is not null)
                    {
                        traslado.TokenEntrega = null;
                        traslado.CodigoEntrega = null;
                        traslado.FechaCodigoEntrega = null;
                        traslado.VenceCodigoEntrega = null;
                        BorrarToma(traslado);
                    }
                    await db.SaveChangesAsync(ct);
                    recibidos.Add(envio.NumeroEnvio);
                }
                // La toma se borra en todo el lote, también en lo que queda pendiente (no llegó):
                // quien lo tomó ya terminó, y lo que queda vuelve a Esperando con el mismo código.
                // Arriba ya se rechazó si otra persona lo tenía tomado. Lo confirmado ya no está por
                // confirmar, así que solo vuelven las filas que quedan.
                if (tokenDelLote is Guid token)
                {
                    foreach (var fila in await FilasDelLoteAsync(token, ct))
                        BorrarToma(fila);
                    await db.SaveChangesAsync(ct);
                }
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Fallo(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (ConfirmadoMientrasTanto)
        {
            // Su recepción ya estaba completada al leerla: otro de soporte terminó primero.
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, ct), ErrorType.Conflict);
        }
        // Solo un choque real dice "otro lo confirmó": la RowVersion del envío o el índice único de
        // la recepción por envío. Cualquier otro error de la base no puede atribuirse a otro de
        // soporte, porque no lo hubo: se registra y sigue al manejador general (ApiExceptionHandler:
        // "error inesperado" con su referencia), como en el resto de los servicios.
        catch (DbUpdateException ex) when (EsChoque(ex))
        {
            log.LogWarning(ex, "Choque al confirmar la recepción de Trámite de los envíos {Envios}.", ids);
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, ct), ErrorType.Conflict);
        }
        catch (DbUpdateException ex)
        {
            log.LogError(ex, "No se pudo guardar la recepción de Trámite de los envíos {Envios}.", ids);
            db.ChangeTracker.Clear();
            throw;
        }
        return Result<RecibirDeTramiteResponse>.Success(new RecibirDeTramiteResponse(recibidos));
    }

    /// <summary>
    /// Si el usuario tiene un CODIGO_REGENERADO en algún envío del lote, posterior (o igual) a la
    /// generación del código vigente de ese envío.
    /// </summary>
    private async Task<bool> VioElCodigoAsync(List<LoteEntrega> lote, Guid usuarioId, CancellationToken ct)
    {
        var ids = lote.Select(x => x.EnvioId).ToList();
        var vistos = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.CodigoRegenerado && x.UsuarioId == usuarioId)
            .Select(x => new { x.EnvioId, x.Fecha })
            .ToListAsync(ct);
        return vistos.Any(v => lote.Any(x => x.EnvioId == v.EnvioId && v.Fecha >= (x.Desde ?? DateTime.MinValue)));
    }

    private static bool EsChoque(DbUpdateException ex) =>
        ex is DbUpdateConcurrencyException || (ex.InnerException as SqlException)?.Number is 2601 or 2627;

    /// <summary>
    /// De los equipos que la pantalla dice confirmar con su problema conocido sin cambios, los que
    /// de verdad lo tienen: su incidencia DANO o INCOMPLETO más reciente (la misma que muestra
    /// <see cref="DetalleAsync"/>) es del mismo tipo que el resultado enviado. Devuelve su
    /// descripción, que queda como observación de la verificación. Lo que no se comprueba no se
    /// rechaza: cuenta como un problema nuevo, con su comentario (obligatorio igual), porque así
    /// el reporte de soporte nunca se pierde.
    /// </summary>
    private async Task<Dictionary<int, string>> ProblemasConocidosAsync(RecibirDeTramiteRequest request, CancellationToken ct)
    {
        var dice = request.EquiposConProblemaConocido?.ToHashSet() ?? [];
        if (dice.Count == 0) return [];
        var reclamados = request.Envios.SelectMany(x => x.Equipos)
            .Where(x => dice.Contains(x.EnvioEquipoId)
                && x.Resultado is ResultadoRecogidaEquipoEnum.Danado or ResultadoRecogidaEquipoEnum.Incompleto)
            .GroupBy(x => x.EnvioEquipoId)
            .ToDictionary(g => g.Key, g => g.First().Resultado == ResultadoRecogidaEquipoEnum.Danado
                ? TiposIncidencia.Dano
                : TiposIncidencia.Incompleto);
        if (reclamados.Count == 0) return [];

        var equipoIds = reclamados.Keys.ToList();
        var incidencias = await db.Incidencias.AsNoTracking()
            .Where(i => i.EnvioEquipoId != null && equipoIds.Contains(i.EnvioEquipoId.Value)
                && (i.Tipo == TiposIncidencia.Dano || i.Tipo == TiposIncidencia.Incompleto))
            .Select(i => new { EnvioEquipoId = i.EnvioEquipoId!.Value, i.Tipo, i.Descripcion, i.FechaCreacion, i.IncidenciaId })
            .ToListAsync(ct);
        return incidencias
            .GroupBy(x => x.EnvioEquipoId)
            .Select(g => g.OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.IncidenciaId).First())
            .Where(x => x.Tipo == reclamados[x.EnvioEquipoId] && !string.IsNullOrWhiteSpace(x.Descripcion))
            .ToDictionary(x => x.EnvioEquipoId, x => x.Descripcion.Trim());
    }

    /// <summary>
    /// Lo pendiente de Trámite: entregado y por confirmar, o traído sin marcar la entrega, con su
    /// traslado todavía activo (la revisión exige su QR o código, y lo traído sin marcar aún no
    /// tiene); o un envío de Trámite que quedó sin traslado (<see cref="SinTrasladoAsync"/>), que
    /// solo se recibe desde la PC con motivo.
    /// </summary>
    private static bool PorConfirmarEn(Envio envio, Dictionary<int, TrasladoTramite> traslados, HashSet<int> sinTraslado) =>
        (traslados.ContainsKey(envio.EnvioId) || sinTraslado.Contains(envio.EnvioId))
        && envio.EstadoEnvio.Codigo is EstadoEnvioCodigos.EntregadoATecnologia or EstadoEnvioCodigos.RecibidoPorTramiteArchivo;

    /// <summary>
    /// De los envíos dados (sin traslado activo), los que son de Trámite pendientes de confirmar
    /// (<see cref="EsDeTramite"/>). Antes los recibía la recepción individual; ahora solo esta vía, y
    /// solo desde la PC con motivo: no vienen de ninguna entrega con QR o código.
    /// </summary>
    private async Task<HashSet<int>> SinTrasladoAsync(IEnumerable<Envio> envios, CancellationToken ct)
    {
        var candidatos = envios.Where(x => x.EstadoEnvio.Codigo is EstadoEnvioCodigos.EntregadoATecnologia
            or EstadoEnvioCodigos.RecibidoPorTramiteArchivo).ToList();
        if (candidatos.Count == 0) return [];
        var ids = candidatos.Select(x => x.EnvioId).ToList();
        var estrategias = await db.Transportes.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId))
            .Select(x => new { x.EnvioId, x.TipoTransporte.Estrategia })
            .ToDictionaryAsync(x => x.EnvioId, x => (EstrategiaTransporteEnum?)x.Estrategia, ct);
        return [.. candidatos
            .Where(x => EsDeTramite(x.Direccion, x.EstadoEnvio.Codigo, estrategias.GetValueOrDefault(x.EnvioId)))
            .Select(x => x.EnvioId)];
    }

    /// <summary>
    /// La recepción abierta del envío (de antes del despliegue o empezada por otro camino), que se
    /// continúa; si no hay, una nueva a nombre de quien confirma. Con el envío ya rastreado.
    /// </summary>
    private async Task<Recepcion> RecepcionAbiertaAsync(Envio envio, Guid usuarioId, DateTime fecha, CancellationToken ct)
    {
        var recepcion = await db.Recepciones.Include(x => x.Equipos)
            .FirstOrDefaultAsync(x => x.EnvioId == envio.EnvioId, ct);
        if (recepcion is not null)
        {
            // Pasó la revisión, así que otro de soporte la completó en el medio (su transacción
            // terminó mientras esta esperaba): se responde como un choque al guardar, diciendo quién.
            if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.Completada or EstadoRecepcionEnum.CompletadaConIncidencia)
                throw new ConfirmadoMientrasTanto();
            recepcion.Envio = envio;
            return recepcion;
        }
        recepcion = new Recepcion
        {
            Envio = envio,
            EnvioId = envio.EnvioId,
            UsuarioQueAsignoId = usuarioId,
            EstadoRecepcion = EstadoRecepcionEnum.Pendiente,
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
        db.Recepciones.Add(recepcion);
        return recepcion;
    }

    /// <summary>
    /// Anota cada equipo en la recepción: lo pedido según lo que soporte vio, y lo ya reportado
    /// como faltante con incidencia (no llegó). Lo que la recepción abierta ya tenía verificado se
    /// respeta; una fila suya aún pendiente se completa en lugar de duplicarse. Lo que ya traía un
    /// problema conocido, confirmado sin cambios, lleva como observación la descripción original.
    /// </summary>
    private void VerificarEquipos(Recepcion recepcion, RecogerEnvioRequest pedido, IEnumerable<int> faltantes,
        Dictionary<int, string> conocidos, Guid usuarioId, DateTime fecha)
    {
        void Anotar(int envioEquipoId, EstadoRecepcionEquipoEnum estado, string? observaciones)
        {
            var fila = recepcion.Equipos.FirstOrDefault(x => x.EnvioEquipoId == envioEquipoId);
            if (fila is not null && fila.EstadoRecepcionEquipo != EstadoRecepcionEquipoEnum.Pendiente) return;
            if (fila is null)
            {
                fila = new RecepcionEquipo { EnvioEquipoId = envioEquipoId, FechaCreacion = fecha, UsuarioCreacionId = usuarioId };
                recepcion.Equipos.Add(fila);
            }
            else
            {
                fila.FechaModificacion = fecha;
                fila.UsuarioModificacionId = usuarioId;
            }
            fila.EstadoRecepcionEquipo = estado;
            fila.FechaVerificacion = fecha;
            fila.Observaciones = observaciones;
        }

        foreach (var equipo in pedido.Equipos)
        {
            if (equipo.Resultado == ResultadoRecogidaEquipoEnum.Recibido)
                Anotar(equipo.EnvioEquipoId, EstadoRecepcionEquipoEnum.Verificado, null);
            else if (conocidos.TryGetValue(equipo.EnvioEquipoId, out var original))
                Anotar(equipo.EnvioEquipoId, EstadoRecepcionEquipoEnum.VerificadoConIncidencia, original);
            else
                Anotar(equipo.EnvioEquipoId, EstadoRecepcionEquipoEnum.VerificadoConIncidencia, equipo.Comentario!.Trim());
        }
        foreach (var envioEquipoId in faltantes)
            Anotar(envioEquipoId, EstadoRecepcionEquipoEnum.VerificadoConIncidencia, NoLlegoFaltante);

        recepcion.EstadoRecepcion = EstadoRecepcionEnum.EnProceso;
        if (recepcion.RecepcionId != 0)
        {
            recepcion.FechaModificacion = fecha;
            recepcion.UsuarioModificacionId = usuarioId;
        }
    }

    /// <remarks>
    /// Del equipo y no del tramo (sin TransporteId): CK_Incidencias_UnSoloAlcance no admite las dos
    /// cosas, y el tramo de Trámite no tiene transporte. Que la cadena se rompió ahí lo dicen la
    /// descripción y el evento de la recepción. El comentario se guarda recortado, como lo mide el validador.
    /// </remarks>
    private static Incidencia IncidenciaDeRecepcion(int envioId, EquipoRecogidoRequest equipo, string entrego, Guid usuarioId, DateTime fecha)
    {
        var (tipo, que) = equipo.Resultado switch
        {
            ResultadoRecogidaEquipoEnum.Falta => (TiposIncidencia.Faltante, "Falta"),
            ResultadoRecogidaEquipoEnum.Incompleto => (TiposIncidencia.Incompleto, "Incompleto"),
            _ => (TiposIncidencia.Dano, "Dañado")
        };
        return new Incidencia
        {
            EnvioId = envioId,
            EnvioEquipoId = equipo.EnvioEquipoId,
            Tipo = tipo,
            Descripcion = $"{que} al recibir en Tecnología de {entrego}: {equipo.Comentario!.Trim()}",
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
    }

    private static string YaLoConfirmo(string numeroEnvio, string quien) => $"El envío {numeroEnvio} ya lo confirmó {quien}.";

    /// <summary>
    /// Quién confirmó, según el último evento RECEPCION_TECNOLOGIA_TRAMITE: su nombre en
    /// UsuariosReferencia o, si no está, el que quedó escrito en la observación.
    /// </summary>
    private Task<string> QuienConfirmoAsync(Confirmacion confirmacion, CancellationToken ct) =>
        QuienConfirmoAsync(db, confirmacion.UsuarioId, confirmacion.Observaciones, ct);

    /// <summary>
    /// Lo mismo, para quien no tiene el servicio a mano (el estado del QR que consulta Trámite).
    /// </summary>
    internal static async Task<string> QuienConfirmoAsync(
        SistemaEnviosDbContext db, Guid? usuarioId, string? observaciones, CancellationToken ct)
    {
        var nombre = usuarioId is Guid id
            ? await db.UsuariosReferencia.AsNoTracking().Where(x => x.UsuarioExternoId == id)
                .Select(x => x.NombreCompleto).FirstOrDefaultAsync(ct)
            : null;
        if (!string.IsNullOrWhiteSpace(nombre)) return nombre.Trim();
        var observacion = observaciones ?? "";
        var fin = observacion.IndexOf(" (", StringComparison.Ordinal);
        return observacion.StartsWith(PrefijoObservacion, StringComparison.Ordinal) && fin > PrefijoObservacion.Length
            ? observacion[PrefijoObservacion.Length..fin]
            : "otra persona de Tecnología";
    }

    private async Task<string> ChoqueAlGuardarAsync(List<int> ids, CancellationToken ct)
    {
        var ultima = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite)
            .OrderByDescending(x => x.Fecha)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .FirstOrDefaultAsync(ct);
        if (ultima is null) return CambioAlGuardar;
        var numero = await db.Envios.AsNoTracking().Where(x => x.EnvioId == ultima.EnvioId).Select(x => x.NumeroEnvio).FirstAsync(ct);
        return YaLoConfirmo(numero, await QuienConfirmoAsync(ultima, ct));
    }

    /// <summary>Los traslados de una entrega por QR o código, con lo que hace falta para revisarla.</summary>
    private static Task<List<LoteEntrega>> LoteEntregaAsync(IQueryable<TrasladoTramite> traslados, CancellationToken ct) => traslados
        .Select(x => new LoteEntrega(x.EnvioId, x.TokenEntrega, x.FechaCodigoEntrega, x.VenceCodigoEntrega, x.UsuarioId, x.EntregadoPorUsuarioId,
            x.EscaneoEntregaPorUsuarioId, x.NombreEscaneoEntrega))
        .ToListAsync(ct);

    /// <summary>
    /// Se escribe a mano, como el de la sede: con espacios, con un guion o en minúsculas. Ninguno
    /// de esos caracteres está en el alfabeto del código.
    /// </summary>
    private static string Normalizar(string? codigo) =>
        new string([.. (codigo ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-')]).ToUpperInvariant();

    private string NombreUsuario()
    {
        var nombre = (string.IsNullOrWhiteSpace(usuario.Name) ? usuario.Email : usuario.Name)?.Trim();
        if (string.IsNullOrWhiteSpace(nombre)) nombre = "Usuario de Tecnología";
        return nombre.Length <= LargoNombre ? nombre : nombre[..LargoNombre];
    }

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    /// <summary>MIN_VENCIMIENTO_CODIGO_TECNOLOGIA, el mismo con que Trámite genera y renueva el código.</summary>
    private Task<int> MinutosCodigoAsync(CancellationToken ct) =>
        VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, ct);

    private sealed record LoteEntrega(int EnvioId, Guid? Token, DateTime? Desde, DateTime? Vence, Guid UsuarioId, Guid? EntregadoPorUsuarioId,
        Guid? TomadoPor, string? NombreToma);

    private sealed record Confirmacion(int EnvioId, Guid? UsuarioId, string? Observaciones, DateTime Fecha);

    /// <summary>Dentro de la transacción: la recepción del envío ya estaba completada por otro.</summary>
    private sealed class ConfirmadoMientrasTanto : Exception;

    public async Task<Result<PendientesTramiteRecepcionResponse>> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure) return Result<PendientesTramiteRecepcionResponse>.Failure(permitido.Error!, permitido.ErrorType);

        // Sin token ni código: la bandeja no da el código de nadie (lo muestra Trámite).
        var porConfirmar = await LotesAsync(PorConfirmar(), conCodigo: false, ct);

        // Solo los huérfanos: envíos de Trámite que quedaron sin traslado activo, que soporte recibe
        // desde la PC con motivo (vía SinQr). Lo que Trámite trajo sin marcar "Entregué en
        // Tecnología" no sale aquí: no se recibe hasta que lo marque y muestre su código.
        var sinDeclarar = await FilasSinTrasladoAsync(ct);
        var detalle = await DetalleAsync(sinDeclarar, ct);
        var envios = sinDeclarar
            .OrderBy(x => x.FechaRecogida).ThenBy(x => x.NumeroEnvio)
            .Select(x => RespuestaEnvio(x, detalle, null))
            .ToList();

        return Result<PendientesTramiteRecepcionResponse>.Success(new PendientesTramiteRecepcionResponse(porConfirmar, envios));
    }

    public async Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorTokenAsync(
        Guid token, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure)
        {
            // Con el permiso pero sin el perfil: el intento queda en el historial del lote (si existe).
            if (permitido.ErrorType == ErrorType.Forbidden)
                await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.TokenEntrega == token), dispositivo, ct);
            return Result<LoteTramiteRecepcionResponse>.Failure(permitido.Error!, permitido.ErrorType);
        }

        // Un QR vencido se muestra igual (Vencido = true): la pantalla dice que Trámite genere uno
        // nuevo. Uno ya confirmado o que nunca existió no tiene nada que mostrar.
        var lotes = await LotesAsync(PorConfirmar().Where(x => x.TokenEntrega == token), conCodigo: true, ct);
        if (lotes.Count == 0) return Result<LoteTramiteRecepcionResponse>.Failure(SinLote, ErrorType.NotFound);
        return await TomarAsync(lotes[0], dispositivo, ct);
    }

    public async Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorCodigoAsync(
        string codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure)
        {
            if (permitido.ErrorType == ErrorType.Forbidden && normalizado.Length > 0)
                await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.CodigoEntrega == normalizado), dispositivo, ct);
            return Result<LoteTramiteRecepcionResponse>.Failure(permitido.Error!, permitido.ErrorType);
        }
        if (normalizado.Length == 0) return Result<LoteTramiteRecepcionResponse>.Failure(SinLote, ErrorType.NotFound);

        // PorConfirmar ya exige el traslado activo: el código de uno cerrado se puede repetir.
        var lotes = await LotesAsync(PorConfirmar().Where(x => x.CodigoEntrega == normalizado), conCodigo: true, ct);
        if (lotes.Count == 0) return Result<LoteTramiteRecepcionResponse>.Failure(SinLote, ErrorType.NotFound);
        // El generador no repite códigos entre traslados activos; si aun así pasara, no se adivina cuál era.
        if (lotes.Select(x => x.Token).Distinct().Count() > 1)
            return Result<LoteTramiteRecepcionResponse>.Failure(CodigoAmbiguo, ErrorType.Conflict);
        return await TomarAsync(lotes[0], dispositivo, ct);
    }

    public async Task<Result> RegistrarIntentoNoAutorizadoAsync(
        Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        if (token is Guid t)
            await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.TokenEntrega == t), dispositivo, ct);
        else if (normalizado.Length > 0)
            await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.CodigoEntrega == normalizado), dispositivo, ct);
        // El mismo mensaje de siempre: no dice si el lote existe.
        return Result.Failure(SoloTecnologia, ErrorType.Forbidden);
    }

    /// <summary>
    /// QR de un solo uso: el primer escaneo (o código escrito) de alguien de Tecnología toma el lote
    /// en todos sus traslados. Quien lo tomó puede reabrirlo; cualquier otra persona recibe
    /// "Ya lo está recibiendo {nombre}.". Quien entregó, el dueño del traslado y quien vio el código
    /// no lo toman (y queda registrado), y un lote vencido se muestra sin tomarlo.
    /// </summary>
    private async Task<Result<LoteTramiteRecepcionResponse>> TomarAsync(
        LoteTramiteRecepcionResponse lote, DatosDispositivo dispositivo, CancellationToken ct)
    {
        static Result<LoteTramiteRecepcionResponse> Fallo(string error, ErrorType tipo) => Result<LoteTramiteRecepcionResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var token = lote.Token!.Value;
        var filas = await FilasDelLoteAsync(token, ct);
        if (filas.Count == 0) return Fallo(SinLote, ErrorType.NotFound);

        // Nadie se confirma a sí mismo, ni quien vio el código sin ser de Trámite (el
        // superadministrador al renovarlo). RecepcionTramiteOpciones lo apaga solo en Development.
        if (!opciones.Value.PermitirConfirmarEntregaPropia)
        {
            string? motivo = null, error = null;
            if (filas.Any(x => x.UsuarioId == usuarioId || x.EntregadoPorUsuarioId == usuarioId))
                (motivo, error) = ("Intentó recibir su propia entrega.", EntregaPropia);
            else if (await VioElCodigoAsync([.. filas.Select(x => new LoteEntrega(x.EnvioId, x.TokenEntrega, x.FechaCodigoEntrega,
                         x.VenceCodigoEntrega, x.UsuarioId, x.EntregadoPorUsuarioId, null, null))], usuarioId, ct))
                (motivo, error) = ("Intentó recibir con un código que generó.", CodigoMostradoPorTi);
            if (motivo is not null)
            {
                var cuando = Ahora();
                foreach (var fila in filas)
                    registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuarioId, cuando,
                        dispositivo: dispositivo, observaciones: motivo);
                await db.SaveChangesAsync(ct);
                return Fallo(error!, ErrorType.Forbidden);
            }
        }
        // Vencido no se confirma por QR ni por código: se muestra (para que Trámite genere otro)
        // sin tomarlo.
        if (lote.Vencido) return Result<LoteTramiteRecepcionResponse>.Success(lote);

        for (var intento = 0; ; intento++)
        {
            var ajena = filas.FirstOrDefault(x => x.EscaneoEntregaPorUsuarioId is Guid quien && quien != usuarioId);
            if (ajena is not null) return Fallo(EscaneoQr.YaLoEstaRecibiendo(NombreToma(ajena)), ErrorType.Conflict);

            // Lo que falte por tomar (todo, la primera vez; nada si quien lo tomó vuelve a abrirlo).
            var sinTomar = filas.Where(x => x.EscaneoEntregaPorUsuarioId is null).ToList();
            if (sinTomar.Count == 0) break;
            var fecha = Ahora();
            var nombre = NombreUsuario();
            foreach (var fila in sinTomar)
            {
                fila.EscaneoEntregaPorUsuarioId = usuarioId;
                fila.NombreEscaneoEntrega = nombre;
                fila.FechaEscaneoEntrega = fecha;
                registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoTecnologia, usuarioId, fecha,
                    dispositivo: dispositivo, observaciones: $"Escaneado en Tecnología por {nombre}.");
            }
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Otra persona lo tomó (o lo confirmó, o Trámite generó otro) a la vez: se relee y
                // se vuelve a mirar una vez.
                db.ChangeTracker.Clear();
                if (intento > 0) return Fallo(CambioAlGuardar, ErrorType.Conflict);
                filas = await FilasDelLoteAsync(token, ct);
                if (filas.Count == 0) return Fallo(SinLote, ErrorType.NotFound);
            }
        }

        var propia = filas.First(x => x.EscaneoEntregaPorUsuarioId == usuarioId);
        return Result<LoteTramiteRecepcionResponse>.Success(lote with { EscaneadoPor = propia.NombreEscaneoEntrega, FechaEscaneo = propia.FechaEscaneoEntrega });
    }

    /// <summary>
    /// Alguien con el permiso de recibir pero sin el perfil (o sin el permiso, desde el
    /// controlador) abrió el lote: queda ESCANEO_NO_AUTORIZADO en cada envío. Si no existe, nada.
    /// </summary>
    private async Task RegistrarSinPerfilAsync(IQueryable<TrasladoTramite> traslados, DatosDispositivo dispositivo, CancellationToken ct)
    {
        var filas = await traslados
            .Select(x => new EntregaDeTraslado(x.EnvioId, x.NombreUsuario, x.EntregadoPorUsuarioId))
            .ToListAsync(ct);
        if (filas.Count == 0) return;
        // Quien está frente a soporte por cada envío, con el mismo nombre que ve Tecnología.
        var entrego = await QuienEntregoAsync(db, filas, ct);
        var fecha = Ahora();
        foreach (var fila in filas)
            registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuario.UserId, fecha,
                dispositivo: dispositivo,
                observaciones: $"Intentó recibir en Tecnología la entrega de {entrego[fila.EnvioId]} sin ser de Tecnología.");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Los traslados del lote que siguen por confirmar, con seguimiento para tomarlos.</summary>
    private Task<List<TrasladoTramite>> FilasDelLoteAsync(Guid token, CancellationToken ct) => db.TrasladosTramite
        .Where(x => x.TokenEntrega == token && x.Activo && x.FechaEntrega != null
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia)
        .ToListAsync(ct);

    /// <summary>
    /// La toma se borra en todos los traslados del lote a la vez: al confirmar y al generar otro
    /// código (TramiteService.RenovarEntregaAsync).
    /// </summary>
    internal static void BorrarToma(TrasladoTramite traslado)
    {
        traslado.EscaneoEntregaPorUsuarioId = null;
        traslado.NombreEscaneoEntrega = null;
        traslado.FechaEscaneoEntrega = null;
    }

    /// <summary>
    /// La toma cuenta solo mientras el código del lote sigue vigente: si nadie la libera, termina
    /// con la vigencia normal del código. Vencida, las columnas quedan pero se ignoran (la próxima
    /// renovación las borra).
    /// </summary>
    internal static bool TomaVigente(TrasladoTramite traslado, int minutos, DateTime ahora) =>
        traslado.EscaneoEntregaPorUsuarioId is not null
        && VigenciaCodigo.Vigente(VigenciaCodigo.Vence(traslado.VenceCodigoEntrega, traslado.FechaCodigoEntrega, minutos), ahora);

    internal static string NombreToma(TrasladoTramite traslado) => NombreToma(traslado.NombreEscaneoEntrega);

    private static string NombreToma(string? nombre) =>
        string.IsNullOrWhiteSpace(nombre) ? "otra persona de Tecnología" : nombre;

    /// <summary>Solo Tecnología, o Global (superadministrador) como en todo el sistema.</summary>
    private async Task<Result> VerificarPerfilAsync(CancellationToken ct)
    {
        if (usuario.UserId is null) return Result.Failure(SinUsuario, ErrorType.Unauthorized);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        return perfil is PerfilAlcance.Tecnologia or PerfilAlcance.Global
            ? Result.Success()
            : Result.Failure(SoloTecnologia, ErrorType.Forbidden);
    }

    /// <summary>
    /// Lo que Trámite dice haber dejado y Tecnología aún no confirma: traslado activo con fecha de
    /// entrega, y el envío sigue en ENTREGADO_TECNOLOGIA.
    /// </summary>
    private IQueryable<TrasladoTramite> PorConfirmar() => db.TrasladosTramite.AsNoTracking()
        .Where(x => x.Activo && x.FechaEntrega != null
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia);

    /// <summary>
    /// Los traslados agrupados en lotes (un token por lote; sin token, uno por envío), del más
    /// viejo al más nuevo.
    /// </summary>
    /// <param name="conCodigo">
    /// Si la respuesta lleva el token y el código: solo cuando quien consulta ya los tiene (por token o
    /// por código). La bandeja no los da: soporte confirmaría sin que Trámite se los mostrara.
    /// </param>
    private async Task<List<LoteTramiteRecepcionResponse>> LotesAsync(IQueryable<TrasladoTramite> traslados, bool conCodigo, CancellationToken ct)
    {
        var filas = await FilasAsync(traslados, ct);
        if (filas.Count == 0) return [];

        var detalle = await DetalleAsync(filas, ct);
        var minutos = await MinutosCodigoAsync(ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;

        return filas
            .GroupBy(x => x.TokenEntrega is Guid token ? ((Guid?)token, 0) : ((Guid?)null, x.EnvioId))
            .Select(g =>
            {
                // Todas las del lote comparten el vencimiento; el más próximo, por si alguna quedara distinta.
                // Sin token (entregado antes del despliegue) no hay QR que valga: como vencido.
                var vence = g.Key.Item1 is null ? null
                    : g.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntrega, x.FechaCodigoEntrega, minutos));
                var vencido = !VigenciaCodigo.Vigente(vence, ahora);
                var envios = g.OrderBy(x => x.NumeroEnvio)
                    .Select(x => RespuestaEnvio(x, detalle, x.FechaEntrega))
                    .ToList();
                // Quién lo tomó (QR de un solo uso): todos los traslados del lote lo dicen a la vez.
                // Vencido el código, la toma terminó: se ignora.
                var toma = vencido ? null : g.FirstOrDefault(x => x.TomadoPor is not null);
                return new LoteTramiteRecepcionResponse(
                    conCodigo ? g.Key.Item1 : null,
                    !conCodigo || g.Key.Item1 is null ? null : g.Select(x => x.CodigoEntrega).FirstOrDefault(x => x is not null),
                    envios[0].EntregadoPor,
                    g.Min(x => x.FechaEntrega),
                    vencido,
                    envios,
                    g.Key.Item1 is not null,
                    toma?.NombreToma, toma?.FechaToma);
            })
            .OrderBy(x => x.EntregadoEn).ThenBy(x => x.EntregadoPor)
            .ToList();
    }

    private static EnvioTramiteRecepcionResponse RespuestaEnvio(Fila fila, Detalle detalle, DateTime? entregadoEn) => new(
        fila.EnvioId,
        fila.NumeroEnvio,
        fila.Filial,
        detalle.QuienEntrego[fila.EnvioId],
        entregadoEn,
        detalle.Faltantes.GetValueOrDefault(fila.EnvioId),
        [.. detalle.Equipos[fila.EnvioId]]);

    private Task<List<Fila>> FilasAsync(IQueryable<TrasladoTramite> traslados, CancellationToken ct) => traslados
        .Select(x => new Fila(
            x.EnvioId,
            x.Envio.NumeroEnvio,
            x.Envio.UbicacionOrigen.Nombre,
            x.TokenEntrega,
            x.CodigoEntrega,
            x.FechaCodigoEntrega,
            x.VenceCodigoEntrega,
            x.FechaRecogida,
            x.FechaEntrega,
            x.NombreUsuario,
            x.EntregadoPorUsuarioId,
            x.EscaneoEntregaPorUsuarioId,
            x.NombreEscaneoEntrega,
            x.FechaEscaneoEntrega))
        .ToListAsync(ct);

    /// <summary>
    /// Los envíos de Trámite que quedaron sin traslado activo (dato viejo o movido a mano): los
    /// únicos que se reciben desde la PC con motivo, porque no hay código ni nadie de Trámite que
    /// lo genere. Sin traslado no hay quién entregó ni cuándo lo recogió: se usa el envío.
    /// </summary>
    private async Task<List<Fila>> FilasSinTrasladoAsync(CancellationToken ct)
    {
        var candidatos = await db.Envios.AsNoTracking()
            .Where(x => (x.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia
                    || x.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTramiteArchivo)
                && !db.TrasladosTramite.Any(t => t.EnvioId == x.EnvioId && t.Activo))
            .Select(x => new
            {
                x.EnvioId,
                x.NumeroEnvio,
                Filial = x.UbicacionOrigen.Nombre,
                x.Direccion,
                x.EstadoEnvio.Codigo,
                Estrategia = x.Transporte == null ? (EstrategiaTransporteEnum?)null : x.Transporte.TipoTransporte.Estrategia,
                Desde = x.FechaModificacion ?? x.FechaCreacion
            })
            .ToListAsync(ct);
        return [.. candidatos
            .Where(x => EsDeTramite(x.Direccion, x.Codigo, x.Estrategia))
            .Select(x => new Fila(x.EnvioId, x.NumeroEnvio, x.Filial, null, null, null, null, x.Desde, null, SinTrasladoEntregadoPor, null,
                null, null, null))];
    }

    /// <summary>Equipos por verificar, cuántos ya faltaban y quién entregó, para todos los envíos de una vez.</summary>
    private async Task<Detalle> DetalleAsync(List<Fila> filas, CancellationToken ct)
    {
        var ids = filas.Select(x => x.EnvioId).Distinct().ToList();
        var equipos = (await PorVerificar(ids)
                .OrderBy(x => x.EnvioEquipoId)
                .Select(x => new
                {
                    x.EnvioId,
                    Equipo = new EquipoTramiteRecepcionResponse(
                        x.EnvioEquipoId,
                        x.Equipo.TipoEquipo.Nombre,
                        x.Equipo.NumeroSerie,
                        x.Equipo.CodigoActivo,
                        // Lo que ya se sabía del equipo (dañado o incompleto en un tramo anterior):
                        // la pantalla lo pre-marca y soporte solo confirma que sigue igual.
                        db.Incidencias
                            .Where(i => i.EnvioEquipoId == x.EnvioEquipoId
                                && (i.Tipo == TiposIncidencia.Dano || i.Tipo == TiposIncidencia.Incompleto))
                            .OrderByDescending(i => i.FechaCreacion).ThenByDescending(i => i.IncidenciaId)
                            .Select(i => i.Descripcion)
                            .FirstOrDefault(),
                        // El tipo de esa misma incidencia (mismo filtro y mismo orden, desempatado
                        // por IncidenciaId): la pantalla elige Dañado o Incompleto por el tipo, no
                        // por el texto, que puede ser libre ("Le falta el cargador").
                        db.Incidencias
                            .Where(i => i.EnvioEquipoId == x.EnvioEquipoId
                                && (i.Tipo == TiposIncidencia.Dano || i.Tipo == TiposIncidencia.Incompleto))
                            .OrderByDescending(i => i.FechaCreacion).ThenByDescending(i => i.IncidenciaId)
                            .Select(i => i.Tipo)
                            .FirstOrDefault())
                })
                .ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.Equipo);

        // Lo ya reportado como faltante no se verifica, pero se dice: entra a la recepción con incidencia.
        var faltantes = (await db.EnvioEquipos.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId)
                    && db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
                .GroupBy(x => x.EnvioId)
                .Select(g => new { EnvioId = g.Key, Cantidad = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => x.EnvioId, x => x.Cantidad);

        return new Detalle(equipos, faltantes, await QuienEntregoAsync(filas, ct));
    }

    private Task<Dictionary<int, string>> QuienEntregoAsync(List<Fila> filas, CancellationToken ct) =>
        QuienEntregoAsync(db, [.. filas.Select(x => new EntregaDeTraslado(x.EnvioId, x.NombreUsuario, x.EntregadoPorUsuarioId))], ct);

    /// <summary>De un traslado, lo que hace falta para saber quién entregó.</summary>
    internal sealed record EntregaDeTraslado(int EnvioId, string NombreUsuario, Guid? EntregadoPorUsuarioId);

    /// <summary>
    /// Quien está frente a soporte por cada envío: quien lo recogió o, si un compañero entregó en
    /// su nombre, ese compañero. Su nombre sale de la observación de la entrega (el que tenía al
    /// entregar) o, si no se puede leer, de UsuariosReferencia. Lo usa también la alerta de entrega
    /// sin confirmar, para que el aviso nombre a la misma persona que verá soporte.
    /// </summary>
    internal static async Task<Dictionary<int, string>> QuienEntregoAsync(
        SistemaEnviosDbContext db, IReadOnlyCollection<EntregaDeTraslado> filas, CancellationToken ct)
    {
        var resultado = filas.ToDictionary(x => x.EnvioId, x => x.NombreUsuario);
        var enNombre = filas.Where(x => x.EntregadoPorUsuarioId is not null).ToList();
        if (enNombre.Count == 0) return resultado;

        var ids = enNombre.Select(x => x.EnvioId).ToList();
        var observaciones = (await db.EventosCustodia.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite)
                .Select(x => new { x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha })
                .ToListAsync(ct))
            .GroupBy(x => x.EnvioId)
            .ToDictionary(g => g.Key, g => g.MaxBy(x => x.Fecha)!);
        var usuarios = enNombre.Select(x => x.EntregadoPorUsuarioId!.Value).Distinct().ToList();
        var nombres = await db.UsuariosReferencia.AsNoTracking()
            .Where(x => usuarios.Contains(x.UsuarioExternoId))
            .Select(x => new { x.UsuarioExternoId, x.NombreCompleto })
            .ToListAsync(ct);

        foreach (var fila in enNombre)
        {
            var nombre = ObservacionEntregaTramite.QuienEnNombre(observaciones.GetValueOrDefault(fila.EnvioId)?.Observaciones, fila.NombreUsuario)
                ?? nombres.FirstOrDefault(x => x.UsuarioExternoId == fila.EntregadoPorUsuarioId)?.NombreCompleto;
            resultado[fila.EnvioId] = string.IsNullOrWhiteSpace(nombre) ? OtroDeTramite : nombre.Trim();
        }
        return resultado;
    }

    /// <summary>
    /// Los equipos que soporte tiene que verificar: no los ya reportados como faltantes en un tramo
    /// anterior (no los tiene nadie), ni los que ya verificó una recepción abierta de antes, que la
    /// confirmación continúa en lugar de duplicar.
    /// </summary>
    private IQueryable<EnvioEquipo> PorVerificar(List<int> envioIds) => db.EnvioEquipos.AsNoTracking()
        .Where(x => envioIds.Contains(x.EnvioId)
            && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante)
            && !db.RecepcionEquipos.Any(r => r.EnvioEquipoId == x.EnvioEquipoId
                && r.EstadoRecepcionEquipo != EstadoRecepcionEquipoEnum.Pendiente
                && r.Recepcion.EstadoRecepcion != EstadoRecepcionEnum.Completada
                && r.Recepcion.EstadoRecepcion != EstadoRecepcionEnum.CompletadaConIncidencia));

    private sealed record Fila(
        int EnvioId,
        string NumeroEnvio,
        string Filial,
        Guid? TokenEntrega,
        string? CodigoEntrega,
        DateTime? FechaCodigoEntrega,
        DateTime? VenceCodigoEntrega,
        DateTime FechaRecogida,
        DateTime? FechaEntrega,
        string NombreUsuario,
        Guid? EntregadoPorUsuarioId,
        Guid? TomadoPor,
        string? NombreToma,
        DateTime? FechaToma);

    private sealed record Detalle(
        ILookup<int, EquipoTramiteRecepcionResponse> Equipos,
        Dictionary<int, int> Faltantes,
        Dictionary<int, string> QuienEntrego);
}
