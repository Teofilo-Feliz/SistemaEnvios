using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Lo que hizo una revisión. Errores cuenta las asignaciones y los envíos que no se pudieron procesar.
/// </summary>
public sealed record ResultadoRevisionCustodia(
    int AlertasEscaneo, int QrVencidos, int AlertasRecepcion, int AlertasSinRecoger, int AlertasTrasladoDemorado,
    int AlertasSedeSinConfirmar, int AlertasTecnologiaSinConfirmar, int Errores)
{
    public bool HuboActividad =>
        AlertasEscaneo + QrVencidos + AlertasRecepcion + AlertasSinRecoger + AlertasTrasladoDemorado
        + AlertasSedeSinConfirmar + AlertasTecnologiaSinConfirmar + Errores > 0;
}

/// <summary>
/// Revisa las entregas a chofer que se quedaron a medias: el chofer escaneó y no confirma (alerta),
/// nadie escaneó el QR (vence y el envío vuelve a quien lo entregó), o el chofer dejó el envío en
/// la filial y la filial no lo verifica (alerta), o lo dejó en la sede y Transportación no lo
/// confirma (alerta a Transportación). Y el tramo de Trámite y Archivo: un envío que
/// espera demasiado en Transportación sin que lo recojan, o que Trámite recogió y no llega a
/// Tecnología (alertas a Trámite), o que Trámite entregó y soporte no confirma (alerta a Tecnología
/// y a Trámite). Los tiempos se leen de ParametrosSistema en cada revisión, así
/// que un cambio del superadministrador vale desde la siguiente; salvo el vencimiento del QR del
/// chofer, que cada QR guarda al crearse (VenceQr) y no cambia con el parámetro.
/// </summary>
/// <remarks>
/// Cada asignación se procesa y se guarda por separado, partiendo de cero (se vuelve a leer y a
/// comprobar): un error en una no detiene a las demás, y si otra instancia del API la procesó
/// entretanto, el RowVersion lo detecta y aquí simplemente se omite. Las alertas no son
/// notificaciones: se marcan en la asignación (una sola vez) y se muestran como alertas abiertas.
/// Las de Trámite y Archivo no tienen asignación: cada envío se procesa por separado igual, y la
/// marca de "ya se avisó" es su evento de custodia con fecha posterior a la entrada al estado
/// (una alerta por envío y por entrada).
/// El calendario laboral (días, feriados e interruptor) sí se recuerda hasta un minuto en caché: un
/// cambio desde otra instancia del API puede tardar ese minuto en notarse aquí.
/// </remarks>
public sealed class ProcesadorAlertasCustodia(
    SistemaEnviosDbContext db,
    IParametrosSistemaService parametros,
    ICalendarioLaboralService calendarioLaboral,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    ILogger<ProcesadorAlertasCustodia> log)
{
    private enum Desenlace { Hecho, Omitido }

    public async Task<ResultadoRevisionCustodia> RevisarAsync(CancellationToken ct)
    {
        var minEscaneo = await parametros.ObtenerValorAsync(ParametrosSistemaCodigos.MinAlertaEscaneo, ct);
        // Leído sin lanzar si falta (como los de la sede): solo cuenta para los QR de antes de guardar su
        // vencimiento; los nuevos traen el suyo en VenceQr.
        var minVencimiento = await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, ct);
        var horasRecepcion = await parametros.ObtenerValorAsync(ParametrosSistemaCodigos.HorasAlertaRecepcionFilial, ct);
        var horasRecogida = await parametros.ObtenerValorAsync(ParametrosSistemaCodigos.HorasAlertaRecogidaTramite, ct);
        var horasTraslado = await parametros.ObtenerValorAsync(ParametrosSistemaCodigos.HorasAlertaTrasladoTramite, ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var limiteEscaneo = ahora.AddMinutes(-minEscaneo);
        var limiteVencimiento = ahora.AddMinutes(-minVencimiento);
        // Las alertas en horas cuentan solo tiempo laboral (sin domingos ni feriados, si así está
        // configurado): un envío del viernes por la tarde no amanece alertado el domingo. Solo
        // cambia el límite; las consultas siguen comparando "fecha <= límite". Las de minutos
        // ocurren mientras alguien opera y siguen con reloj.
        var calendario = await calendarioLaboral.ObtenerAsync(ct);
        var limiteRecepcion = TiempoLaboral.RetrocederHorasLaborales(ahora, horasRecepcion, calendario);
        var limiteRecogida = TiempoLaboral.RetrocederHorasLaborales(ahora, horasRecogida, calendario);
        var limiteTraslado = TiempoLaboral.RetrocederHorasLaborales(ahora, horasTraslado, calendario);
        var errores = 0;

        var porAlertarEscaneo = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                && x.FechaPrimerEscaneo != null && x.FechaPrimerEscaneo <= limiteEscaneo && x.FechaAlertaEscaneo == null)
            .Select(x => x.AsignacionChoferId).ToListAsync(ct);
        var alertasEscaneo = 0;
        foreach (var id in porAlertarEscaneo)
        {
            var r = await ProcesarAsync(DeAsignacion, id, "alerta de escaneo", () => AlertarEscaneoAsync(id, limiteEscaneo, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasEscaneo++;
        }

        // Un QR escaneado no vence nunca por tiempo: el chofer estuvo ahí, y lo que falta es que
        // confirme (para eso está la alerta de escaneo y, si hace falta, el retiro declarado).
        var porVencer = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                && x.FechaPrimerEscaneo == null
                // El vencimiento que se le fijó al crearlo; las de antes de guardarlo, con el valor vigente.
                && ((x.VenceQr != null && x.VenceQr <= ahora) || (x.VenceQr == null && x.FechaEntrega <= limiteVencimiento))
                // Las que creó la migración de la Fase 7 (entregadas con el flujo anterior): los
                // equipos ya salieron de la filial, así que "volver a EN_FILIAL" sería falso. Se
                // quedan en "Recepción del chofer" hasta que él o Transportación confirmen.
                && x.EntregadoPorUsuarioId != UsuarioSistema.Id)
            .Select(x => x.AsignacionChoferId).ToListAsync(ct);
        var vencidos = 0;
        foreach (var id in porVencer)
        {
            var r = await ProcesarAsync(DeAsignacion, id, "vencimiento del QR",
                () => VencerAsync(id, minVencimiento, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) vencidos++;
        }

        var porAlertarRecepcion = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && x.FechaEntregaDestino != null && x.FechaEntregaDestino <= limiteRecepcion && x.FechaAlertaRecepcion == null
                && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial)
            .Select(x => x.AsignacionChoferId).ToListAsync(ct);
        var alertasRecepcion = 0;
        foreach (var id in porAlertarRecepcion)
        {
            var r = await ProcesarAsync(DeAsignacion, id, "alerta de recepción", () => AlertarRecepcionAsync(id, limiteRecepcion, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasRecepcion++;
        }

        // El chofer pulsó "Entregué en la sede" y Transportación no confirma. Cuenta desde la entrega
        // del chofer (FechaEntregaDestino, que la renovación del código no cambia) y alerta una sola
        // vez por asignación (FechaAlertaRecepcion; la alerta de la filial usa el mismo campo, pero
        // con el envío en PENDIENTE_RECEPCION_FILIAL, así que no se cruzan).
        var minSede = await MinAlertaConfirmacionSedeAsync(ct);
        var limiteSede = ahora.AddMinutes(-minSede);
        var porAlertarSede = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && x.FechaEntregaDestino != null && x.FechaEntregaDestino <= limiteSede && x.FechaAlertaRecepcion == null
                && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion)
            .Select(x => x.AsignacionChoferId).ToListAsync(ct);
        var alertasSede = 0;
        foreach (var id in porAlertarSede)
        {
            var r = await ProcesarAsync(DeAsignacion, id, "alerta de entrega en la sede sin confirmar",
                () => AlertarSedeSinConfirmarAsync(id, limiteSede, minSede, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasSede++;
        }

        var porAlertarSinRecoger = await SinRecogerQuery(limiteRecogida).Select(x => x.EnvioId).ToListAsync(ct);
        var alertasSinRecoger = 0;
        foreach (var id in porAlertarSinRecoger)
        {
            var r = await ProcesarAsync(DeEnvio, id, "alerta de envío sin recoger",
                () => AlertarSinRecogerAsync(id, limiteRecogida, horasRecogida, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasSinRecoger++;
        }

        var porAlertarTraslado = await TrasladoDemoradoQuery(limiteTraslado).Select(x => x.TrasladoTramiteId).ToListAsync(ct);
        var alertasTraslado = 0;
        foreach (var id in porAlertarTraslado)
        {
            var r = await ProcesarAsync(DeTraslado, id, "alerta de traslado demorado",
                () => AlertarTrasladoDemoradoAsync(id, limiteTraslado, horasTraslado, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasTraslado++;
        }

        // Trámite pulsó "Entregué en Tecnología" y soporte no confirma. Cuenta desde la entrega
        // declarada (FechaEntrega, que renovar el QR no cambia) y alerta una vez por entrega: la
        // marca es el evento con fecha posterior a ella.
        var minTecnologia = await MinAlertaConfirmacionTecnologiaAsync(ct);
        var limiteTecnologia = ahora.AddMinutes(-minTecnologia);
        var porAlertarTecnologia = await TecnologiaSinConfirmarQuery(limiteTecnologia).Select(x => x.TrasladoTramiteId).ToListAsync(ct);
        var alertasTecnologia = 0;
        foreach (var id in porAlertarTecnologia)
        {
            var r = await ProcesarAsync(DeTraslado, id, "alerta de entrega en Tecnología sin confirmar",
                () => AlertarTecnologiaSinConfirmarAsync(id, limiteTecnologia, minTecnologia, ahora, ct), ct);
            if (r is null) errores++; else if (r == Desenlace.Hecho) alertasTecnologia++;
        }

        db.ChangeTracker.Clear();
        return new ResultadoRevisionCustodia(alertasEscaneo, vencidos, alertasRecepcion, alertasSinRecoger, alertasTraslado,
            alertasSede, alertasTecnologia, errores);
    }

    /// <summary>Si el parámetro aún no está en la base (script sin correr), vale este.</summary>
    private const int MinAlertaConfirmacionSedePorDefecto = 30;

    /// <summary>Igual que el de la sede: si MIN_ALERTA_CONFIRMACION_TECNOLOGIA aún no está en la base.</summary>
    private const int MinAlertaConfirmacionTecnologiaPorDefecto = 30;

    /// <summary>
    /// MIN_ALERTA_CONFIRMACION_SEDE. Se lee directo y no con <see cref="IParametrosSistemaService"/>,
    /// que falla si falta: un parámetro nuevo sin sembrar no debe apagar las demás alertas.
    /// </summary>
    private Task<int> MinAlertaConfirmacionSedeAsync(CancellationToken ct) =>
        MinutosAsync(ParametrosSistemaCodigos.MinAlertaConfirmacionSede, MinAlertaConfirmacionSedePorDefecto, ct);

    /// <summary>MIN_ALERTA_CONFIRMACION_TECNOLOGIA, leído igual que el de la sede.</summary>
    private Task<int> MinAlertaConfirmacionTecnologiaAsync(CancellationToken ct) =>
        MinutosAsync(ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia, MinAlertaConfirmacionTecnologiaPorDefecto, ct);

    private async Task<int> MinutosAsync(string codigo, int porDefecto, CancellationToken ct) =>
        await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == codigo)
            .Select(x => (int?)x.Valor).FirstOrDefaultAsync(ct)
        ?? porDefecto;

    // Para el registro de errores: qué se estaba procesando.
    private const string DeAsignacion = "la asignación de chofer";
    private const string DeEnvio = "el envío";
    private const string DeTraslado = "el traslado de Trámite";

    /// <param name="sobre">Qué se procesa (asignación, envío o traslado), para el registro.</param>
    /// <returns>El desenlace, o null si falló (queda en el registro y se sigue con las demás).</returns>
    private async Task<Desenlace?> ProcesarAsync(string sobre, int id, string que, Func<Task<Desenlace>> trabajo, CancellationToken ct)
    {
        try
        {
            db.ChangeTracker.Clear();
            return await trabajo();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Otra instancia (o el chofer, o quien entregó) la cambió entretanto: ya no es de aquí.
            return Desenlace.Omitido;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Falló la {Que} de {Sobre} {Id}.", que, sobre, id);
            return null;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Envíos internos hacia Tecnología que esperan en Transportación (RECIBIDO_TRANSPORTACION) desde
    /// antes de <paramref name="limite"/>, sin recepción abierta ni traslado, y sin alerta desde que
    /// entraron al estado. La entrada es el último historial hacia RECIBIDO_TRANSPORTACION (si no
    /// hay, la última modificación del envío, igual que la bandeja de Trámite). También los que
    /// llegaron con todos sus equipos faltantes: siguen siendo de Trámite.
    /// </summary>
    private IQueryable<CandidatoSinRecoger> SinRecogerQuery(DateTime limite) => db.Envios.AsNoTracking()
        .Where(x => x.Direccion == DireccionEnvioEnum.HaciaTecnologia
            && x.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTransportacion
            && x.Transporte != null
            && x.Transporte.TipoTransporte.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional
            && !db.Recepciones.Any(r => r.EnvioId == x.EnvioId)
            && !db.TrasladosTramite.Any(t => t.EnvioId == x.EnvioId && t.Activo))
        .Select(x => new CandidatoSinRecoger
        {
            EnvioId = x.EnvioId,
            Entrada = db.HistorialEstadosEnvio
                .Where(h => h.EnvioId == x.EnvioId && h.EstadoEnvioId == x.EstadoEnvioId)
                .Max(h => (DateTime?)h.Fecha) ?? x.FechaModificacion ?? x.FechaCreacion
        })
        .Where(x => x.Entrada <= limite
            && !db.EventosCustodia.Any(ev => ev.EnvioId == x.EnvioId
                && ev.Tipo == TiposEventoCustodia.AlertaSinRecoger && ev.Fecha >= x.Entrada));

    private sealed class CandidatoSinRecoger
    {
        public int EnvioId { get; init; }
        public DateTime Entrada { get; init; }
    }

    /// <summary>
    /// Traslados de Trámite abiertos (recogido y sin entregar, el envío en RECIBIDO_TRAMITE_ARCHIVO)
    /// desde antes de <paramref name="limite"/>, sin alerta desde la recogida. La recogida es la
    /// entrada al estado: el mismo paso crea el traslado y el historial, con la misma fecha.
    /// </summary>
    private IQueryable<TrasladoTramite> TrasladoDemoradoQuery(DateTime limite) => db.TrasladosTramite.AsNoTracking()
        .Where(x => x.Activo && x.FechaEntrega == null
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTramiteArchivo
            && x.FechaRecogida <= limite
            && !db.EventosCustodia.Any(ev => ev.EnvioId == x.EnvioId
                && ev.Tipo == TiposEventoCustodia.AlertaTrasladoDemorado && ev.Fecha >= x.FechaRecogida));

    /// <summary>
    /// Entregas de Trámite en Tecnología declaradas (traslado activo con <c>FechaEntrega</c>) desde
    /// antes de <paramref name="limite"/>, con el envío todavía en ENTREGADO_TECNOLOGIA (por
    /// confirmar) y sin alerta desde esa entrega. Lo que quedó sin traslado, o en
    /// RECIBIDO_TRAMITE_ARCHIVO sin marcar la entrega, no cuenta: no hay entrega desde la que medir.
    /// </summary>
    private IQueryable<TrasladoTramite> TecnologiaSinConfirmarQuery(DateTime limite) => db.TrasladosTramite.AsNoTracking()
        .Where(x => x.Activo && x.FechaEntrega != null && x.FechaEntrega <= limite
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia
            && !db.EventosCustodia.Any(ev => ev.EnvioId == x.EnvioId
                && ev.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar && ev.Fecha >= x.FechaEntrega));

    private async Task<Desenlace> AlertarTecnologiaSinConfirmarAsync(int trasladoId, DateTime limite, int minutos, DateTime ahora, CancellationToken ct)
    {
        // Se vuelve a comprobar todo: entre la consulta y aquí soporte pudo confirmar.
        var t = await TecnologiaSinConfirmarQuery(limite).Include(x => x.Envio)
            .SingleOrDefaultAsync(x => x.TrasladoTramiteId == trasladoId, ct);
        if (t is null) return Desenlace.Omitido;

        // El mismo nombre que verá soporte al confirmar (quien entregó en nombre de otro, si fue así).
        var entrego = (await RecepcionTramiteService.QuienEntregoAsync(db,
            [new RecepcionTramiteService.EntregaDeTraslado(t.EnvioId, t.NombreUsuario, t.EntregadoPorUsuarioId)], ct))[t.EnvioId];
        registro.Registrar(t.EnvioId, TiposEventoCustodia.AlertaTecnologiaSinConfirmar, null, ahora,
            observaciones: $"Trámite y Archivo entregó el envío hace más de {minutos} min y Tecnología no lo ha confirmado.");
        // A Tecnología, que es quien confirma, y a Trámite, que sigue respondiendo por el envío.
        db.Notificaciones.AddRange(
            AvisosDeCustodia.TecnologiaSinConfirmar(t.Envio, entrego, minutos, AvisosDeCustodia.DestinoTecnologia, ahora),
            AvisosDeCustodia.TecnologiaSinConfirmar(t.Envio, entrego, minutos, AvisosDeCustodia.DestinoTramite, ahora));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    private async Task<Desenlace> AlertarSinRecogerAsync(int envioId, DateTime limite, int horas, DateTime ahora, CancellationToken ct)
    {
        // Se vuelve a comprobar todo: entre la consulta y aquí pudo recogerse o recibirse.
        if (!await SinRecogerQuery(limite).AnyAsync(x => x.EnvioId == envioId, ct))
            return Desenlace.Omitido;

        var envio = await db.Envios.AsNoTracking().SingleAsync(x => x.EnvioId == envioId, ct);
        registro.Registrar(envioId, TiposEventoCustodia.AlertaSinRecoger, null, ahora,
            observaciones: $"El envío lleva más de {horas} h en Transportación sin que Trámite y Archivo lo recoja.");
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(envio, horas, ahora));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    private async Task<Desenlace> AlertarTrasladoDemoradoAsync(int trasladoId, DateTime limite, int horas, DateTime ahora, CancellationToken ct)
    {
        var t = await TrasladoDemoradoQuery(limite).Include(x => x.Envio)
            .SingleOrDefaultAsync(x => x.TrasladoTramiteId == trasladoId, ct);
        if (t is null) return Desenlace.Omitido;

        registro.Registrar(t.EnvioId, TiposEventoCustodia.AlertaTrasladoDemorado, null, ahora,
            observaciones: $"{t.NombreUsuario} recogió el envío hace más de {horas} h y no lo ha entregado en Tecnología.");
        db.Notificaciones.Add(AvisosDeCustodia.TrasladoDemorado(t.Envio, t.NombreUsuario, horas, ahora));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    private async Task<Desenlace> AlertarEscaneoAsync(int asignacionId, DateTime limite, DateTime ahora, CancellationToken ct)
    {
        var a = await db.AsignacionesChofer.Include(x => x.Envio).Include(x => x.ChoferInterno)
            .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
        if (!a.Activa || a.Resultado != ResultadoAsignacionChoferEnum.Pendiente
            || a.FechaPrimerEscaneo is null || a.FechaPrimerEscaneo > limite || a.FechaAlertaEscaneo is not null)
            return Desenlace.Omitido;

        a.FechaAlertaEscaneo = ahora;
        registro.Registrar(a.EnvioId, TiposEventoCustodia.AlertaEscaneoSinConfirmar, null, ahora, a.AsignacionChoferId,
            a.ChoferInternoId, observaciones: "El chofer escaneó el QR y no ha confirmado los equipos.");
        var minutos = (int)Math.Round((ahora - a.FechaPrimerEscaneo.Value).TotalMinutes);
        // En un cambio de chofer en el camino responde el chofer anterior, y el asunto es solo de
        // Transportación: la filial no entregó nada.
        var anterior = a.EntregadoPorChoferInternoId is int anteriorId
            ? await db.ChoferesInternos.AsNoTracking().Where(x => x.ChoferInternoId == anteriorId).Select(x => x.NombreCompleto).SingleAsync(ct)
            : null;
        var responde = anterior is null ? "responde quien entregó" : $"sigue respondiendo el chofer {anterior}";
        db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(a.EnvioId, AvisosDeCustodia.TipoEscaneoSinConfirmar,
                "Chofer sin confirmar",
                $"El chofer {a.ChoferInterno.NombreCompleto} escaneó el QR de {a.Envio.NumeroEnvio} hace {minutos} min y no ha confirmado los equipos. Hasta que confirme, {responde}.",
                ahora)
            .Where(n => anterior is null || n.DestinatarioRol == AvisosDeCustodia.DestinoTransportacion));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    private async Task<Desenlace> AlertarRecepcionAsync(int asignacionId, DateTime limite, DateTime ahora, CancellationToken ct)
    {
        var a = await db.AsignacionesChofer.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino).Include(x => x.ChoferInterno)
            .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
        if (!a.Activa || a.Resultado != ResultadoAsignacionChoferEnum.Confirmada || a.FechaEntregaDestino is null
            || a.FechaEntregaDestino > limite || a.FechaAlertaRecepcion is not null
            || a.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.PendienteRecepcionFilial)
            return Desenlace.Omitido;

        a.FechaAlertaRecepcion = ahora;
        registro.Registrar(a.EnvioId, TiposEventoCustodia.AlertaRecepcionPendiente, null, ahora, a.AsignacionChoferId,
            a.ChoferInternoId, observaciones: "El chofer entregó en la filial y la filial no ha verificado los equipos.");
        var horas = (int)Math.Floor((ahora - a.FechaEntregaDestino.Value).TotalHours);
        db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(a.EnvioId, AvisosDeCustodia.TipoRecepcionPendiente,
            "Recepción pendiente",
            $"El chofer {a.ChoferInterno.NombreCompleto} entregó {a.Envio.NumeroEnvio} en {a.Envio.UbicacionDestino.Nombre} hace {horas} h y la filial no ha verificado los equipos.",
            ahora));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    private async Task<Desenlace> AlertarSedeSinConfirmarAsync(int asignacionId, DateTime limite, int minutos, DateTime ahora, CancellationToken ct)
    {
        var a = await db.AsignacionesChofer.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio).Include(x => x.ChoferInterno)
            .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
        // Se vuelve a comprobar todo: entre la consulta y aquí Transportación pudo confirmar.
        if (!a.Activa || a.Resultado != ResultadoAsignacionChoferEnum.Confirmada || a.FechaEntregaDestino is null
            || a.FechaEntregaDestino > limite || a.FechaAlertaRecepcion is not null
            || a.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.PendienteRecepcionTransportacion)
            return Desenlace.Omitido;

        a.FechaAlertaRecepcion = ahora;
        registro.Registrar(a.EnvioId, TiposEventoCustodia.AlertaSedeSinConfirmar, null, ahora, a.AsignacionChoferId,
            a.ChoferInternoId, observaciones: $"El chofer entregó en la sede hace más de {minutos} min y Transportación no lo ha confirmado.");
        // Solo a Transportación, que es quien confirma: Global lo ve sin otra fila.
        db.Notificaciones.Add(AvisosDeCustodia.SedeSinConfirmar(a.Envio, a.ChoferInterno.NombreCompleto, minutos, ahora));
        await db.SaveChangesAsync(ct);
        return Desenlace.Hecho;
    }

    /// <summary>
    /// El QR nunca se escaneó: el envío vuelve al estado desde el que se entregó. En un cambio de
    /// chofer en ruta, además, el envío sigue con el chofer anterior (su asignación se reactiva).
    /// </summary>
    /// <remarks>
    /// Dos guardados en una transacción, por el índice único de asignación activa: la del chofer
    /// nuevo tiene que quedar inactiva antes de reactivar la del anterior.
    /// </remarks>
    /// <param name="minutos">MIN_VENCIMIENTO_QR_CHOFER vigente: solo para las asignaciones sin VenceQr.</param>
    private async Task<Desenlace> VencerAsync(int asignacionId, int minutos, DateTime ahora, CancellationToken ct)
    {
        var desenlace = Desenlace.Omitido;
        await EntregasAChofer.EnTransaccionAsync(db, async () =>
        {
            db.ChangeTracker.Clear();
            desenlace = Desenlace.Omitido;
            var a = await db.AsignacionesChofer
                .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
                .Include(x => x.Envio).ThenInclude(x => x.UbicacionOrigen)
                .Include(x => x.ChoferInterno)
                .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
            var vence = a.VenceQr ?? VigenciaCodigo.VenceEn(a.FechaEntrega, minutos);
            if (!a.Activa || a.Resultado != ResultadoAsignacionChoferEnum.Pendiente
                || a.FechaPrimerEscaneo is not null || VigenciaCodigo.Vigente(vence, ahora))
                return;

            // Lo que duró de verdad ese QR, aunque el parámetro haya cambiado después.
            var duro = VigenciaCodigo.Texto((int)Math.Round((vence - a.FechaEntrega).TotalMinutes));
            var observacion = $"QR vencido: el chofer no lo escaneó en {duro}.";
            var origen = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == a.EstadoOrigenId, ct);
            var vuelta = await maquina.AplicarAsync(a.Envio, origen.Codigo, UsuarioSistema.Id, ahora, observacion, ct);
            if (vuelta.IsFailure) throw new InvalidOperationException(vuelta.Error);

            a.Resultado = ResultadoAsignacionChoferEnum.Vencida;
            a.Activa = false;
            a.FechaFin = ahora;
            a.Motivo = observacion;
            var interno = await db.TransportesInternos.SingleAsync(x => x.TransporteId == a.TransporteId, ct);
            if (!interno.EntregaConfirmada) interno.FechaEntregaTransportacion = null;
            registro.Registrar(a.EnvioId, TiposEventoCustodia.QrVencido, null, ahora, a.AsignacionChoferId,
                a.ChoferInternoId, observaciones: observacion);
            var adonde = origen.Codigo switch
            {
                EstadoEnvioCodigos.EnFilial => $"El envío volvió a la filial {a.Envio.UbicacionOrigen.Nombre}.",
                EstadoEnvioCodigos.EnTransportacion => "El envío volvió a Transportación.",
                _ => "El envío sigue con el chofer anterior; Transportación decide cómo continúa."
            };
            // En un cambio de chofer en el camino el envío no pasa por la filial: el aviso es solo
            // para Transportación, que es quien decide cómo sigue.
            db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(a.EnvioId, AvisosDeCustodia.TipoQrVencido,
                    "QR vencido",
                    $"El QR de {a.Envio.NumeroEnvio} venció: el chofer {a.ChoferInterno.NombreCompleto} no lo escaneó en {duro}. {adonde}",
                    ahora)
                .Where(n => a.EntregadoPorChoferInternoId is null || n.DestinatarioRol == AvisosDeCustodia.DestinoTransportacion));
            await db.SaveChangesAsync(ct);

            if (a.EntregadoPorChoferInternoId is int anterior)
            {
                await EntregasAChofer.ReactivarAnteriorAsync(db, a.EnvioId, anterior, ct);
                await db.SaveChangesAsync(ct);
            }
            desenlace = Desenlace.Hecho;
        }, ct);
        return desenlace;
    }
}
