using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Notificaciones;

/// <param name="reloj">Para los avisos que se cierran por tiempo. Opcional: sin él vale el del sistema.</param>
public sealed class NotificacionService(
    SistemaEnviosDbContext db, IUserContext users, IAlcanceEnvios alcance, TimeProvider? reloj = null) : INotificacionService
{
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    public async Task<Result<PaginaResponse<NotificacionResponse>>> ListarAsync(ConsultarNotificacionesRequest request, CancellationToken ct = default)
    {
        // Solo el listado de Tecnología se pide por rol. Los avisos de filial y de Transportación
        // traen datos de cada filial: esos los reparte ListarMiasAsync según el perfil, porque un
        // rol elegido por el navegador dejaría a cualquiera leer los de otra filial.
        if (!request.Rol.Equals(AvisosDeCustodia.DestinoTecnologia, StringComparison.OrdinalIgnoreCase))
            return Result<PaginaResponse<NotificacionResponse>>.Failure(
                "Consulte sus notificaciones en /api/notificaciones/mias.", ErrorType.Forbidden);
        // Y solo Tecnología (o Global): traen envíos de todas las filiales.
        if (!(await alcance.ResolverPerfilAsync(ct)).EsTecnologia())
            return Result<PaginaResponse<NotificacionResponse>>.Failure(
                "Estos avisos son de Tecnología. Consulte los suyos en la campana.", ErrorType.Forbidden);

        // El aviso a Tecnología dice "hay un envío esperándote". En cuanto lo reciben deja de ser
        // cierto, así que desaparece solo. Eso es lo que sustituye al acuse de lectura: el aviso
        // lo cierra el trabajo hecho, no un botón de "ya lo vi". Los envíos internos que llegan a
        // Transportación ya no le avisan a Tecnología (le avisan a Trámite y Archivo).
        // Solo los avisos que el código emite a Tecnología: la copia de otro aviso que el Global le
        // agregue a Tecnología (Configuración → Notificaciones) no dice "el envío te espera" y se ve
        // en la campana, con la regla de su tipo.
        var q = db.Notificaciones.AsNoTracking().Where(x =>
            x.DestinatarioRol == AvisosDeCustodia.DestinoTecnologia
            && (x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar || x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial
                || !TiposConReglaPropia.Contains(x.Tipo))
            && EstadosEsperandoATecnologia.Contains(x.Envio!.EstadoEnvio.Codigo));

        return Result<PaginaResponse<NotificacionResponse>>.Success(await PaginarAsync(q, request, ct));
    }

    /// <summary>
    /// La campana y la pantalla de notificaciones: el servidor decide qué le toca a cada perfil,
    /// no el navegador.
    /// - Global (el superadministrador): todo, un aviso por evento aunque se haya guardado para
    ///   varias áreas (ver <see cref="DelPerfil"/>). Es el único que puede pedir también las ya resueltas.
    /// - Tecnología: solo el aviso de envíos esperando a ser retirados.
    /// - Trámite y Archivo: solo los suyos (envíos por recoger en Transportación y sus alertas).
    /// - Transportación: las alertas de custodia de todas las filiales.
    /// - Filial: las alertas de custodia de sus envíos (los que salen de ella o van hacia ella).
    /// Aparte de lo que resuelve cada aviso, el usuario que lo abre lo saca de SU campana
    /// (<see cref="ConsultarMisNotificacionesRequest.OcultarLeidas"/>, <see cref="MarcarLeidaAsync"/>).
    /// </summary>
    public async Task<Result<PaginaResponse<NotificacionResponse>>> ListarMiasAsync(
        ConsultarMisNotificacionesRequest request, CancellationToken ct = default)
    {
        var perfil = await alcance.ResolverPerfilAsync(ct);
        var q = DelPerfil(perfil);

        var todas = perfil == PerfilAlcance.Global && request.IncluirResueltas;
        var desdeProblema = await DesdeProblemaEnTecnologiaAsync(ct);
        var hoyRd = DiaRd.Hoy(_reloj);
        if (!todas) q = Pendientes(q, desdeProblema, hoyRd);

        if (!string.IsNullOrWhiteSpace(request.Tipo))
        {
            var tipo = request.Tipo.Trim();
            q = q.Where(x => x.Tipo == tipo);
        }
        if (!string.IsNullOrWhiteSpace(request.Buscar))
        {
            var buscar = request.Buscar.Trim();
            q = q.Where(x => x.Envio != null && x.Envio.NumeroEnvio.Contains(buscar));
        }
        // La campana no muestra lo que el usuario ya abrió; "Ver todas" sí, marcado como leído.
        // Solo las suyas: otro usuario del mismo perfil lo sigue viendo hasta abrirlo él.
        var usuarioId = users.UserId;
        if (request.OcultarLeidas && usuarioId is Guid quien) q = SinLeer(q, quien);

        var pagina = await PaginarAsync(q, request, ct);
        var ids = pagina.Items.Select(x => x.NotificacionId).ToList();

        // Con las resueltas mezcladas, cada fila dice si lo que avisaba sigue pendiente.
        HashSet<long>? pendientes = null;
        if (todas)
            pendientes = (await Pendientes(db.Notificaciones.AsNoTracking().Where(x => ids.Contains(x.NotificacionId)), desdeProblema, hoyRd)
                .Select(x => x.NotificacionId).ToListAsync(ct)).ToHashSet();
        // Con ocultarLeidas ninguna de la página está leída: no hace falta preguntar.
        var leidas = !request.OcultarLeidas && usuarioId is Guid lector && ids.Count > 0
            ? (await db.NotificacionesLeidas.AsNoTracking()
                .Where(l => l.UsuarioId == lector && ids.Contains(l.NotificacionId))
                .Select(l => l.NotificacionId).ToListAsync(ct)).ToHashSet()
            : [];
        if (pendientes is null && leidas.Count == 0) return Result<PaginaResponse<NotificacionResponse>>.Success(pagina);

        return Result<PaginaResponse<NotificacionResponse>>.Success(pagina with
        {
            Items = pagina.Items.Select(x => x with
            {
                Pendiente = pendientes?.Contains(x.NotificacionId) ?? x.Pendiente,
                Leida = leidas.Contains(x.NotificacionId)
            }).ToList()
        });
    }

    /// <summary>
    /// El usuario abrió el aviso (lo tocó en la campana, en "Ver todas" o en el "Ver" del toast):
    /// deja de salir en su campana. Solo un aviso de su campana (el mismo filtro por perfil que
    /// <see cref="ListarMiasAsync"/>, resuelto o no: en "Ver todas" el Global abre también los
    /// resueltos); si no, NotFound y no se guarda nada. Marcarlo otra vez no hace nada.
    /// </summary>
    public async Task<Result> MarcarLeidaAsync(long notificacionId, CancellationToken ct = default)
    {
        if (users.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (!await DelPerfil(perfil).AnyAsync(x => x.NotificacionId == notificacionId, ct))
            return Result.Failure("La notificación no existe o no es de su campana.", ErrorType.NotFound);

        await GuardarLeidasAsync(usuarioId, [notificacionId], ct);
        return Result.Success();
    }

    /// <summary>
    /// "Marcar todas como leídas": lo que hoy cuenta la campana del usuario (pendientes de su perfil
    /// que aún no abrió). Los resueltos no se marcan: ya no están en la campana.
    /// </summary>
    public async Task<Result<MarcadasComoLeidasResponse>> MarcarTodasLeidasAsync(long? hastaId = null, CancellationToken ct = default)
    {
        if (users.UserId is not Guid usuarioId)
            return Result<MarcadasComoLeidasResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var perfil = await alcance.ResolverPerfilAsync(ct);
        var ids = await CampanaSinLeer(perfil, usuarioId, await DesdeProblemaEnTecnologiaAsync(ct), DiaRd.Hoy(_reloj), hastaId)
            .Select(x => x.NotificacionId).ToListAsync(ct);

        var marcadas = await GuardarLeidasAsync(usuarioId, ids, ct);
        return Result<MarcadasComoLeidasResponse>.Success(new MarcadasComoLeidasResponse(marcadas));
    }

    /// <summary>
    /// Lo que cuenta la campana del usuario: pendientes de su perfil que aún no abrió. Con
    /// <paramref name="hastaId"/>, solo hasta ese id (lo que el usuario tenía a la vista: un aviso
    /// que llegó en el último instante no se marca sin haber sonado). Interna para la prueba de
    /// traducción a SQL Server.
    /// </summary>
    internal IQueryable<Notificacion> CampanaSinLeer(PerfilAlcance perfil, Guid usuarioId, DateTime desdeProblemaEnTecnologia,
        DateOnly hoyRd, long? hastaId = null)
    {
        var q = SinLeer(Pendientes(DelPerfil(perfil), desdeProblemaEnTecnologia, hoyRd), usuarioId);
        return hastaId is long tope ? q.Where(x => x.NotificacionId <= tope) : q;
    }

    private IQueryable<Notificacion> SinLeer(IQueryable<Notificacion> q, Guid usuarioId) =>
        q.Where(x => !db.NotificacionesLeidas.Any(l => l.UsuarioId == usuarioId && l.NotificacionId == x.NotificacionId));

    /// <summary>
    /// Guarda las lecturas que falten y devuelve cuántas guardó. Si otra pestaña del mismo usuario
    /// marcó alguna en el mismo instante (choque con la clave primaria), se vuelve a mirar qué
    /// falta y se reintenta una vez: marcar es idempotente, no un error para el usuario.
    /// </summary>
    private async Task<int> GuardarLeidasAsync(Guid usuarioId, IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            if (ids.Count == 0) return 0;
            var yaLeidas = await db.NotificacionesLeidas.AsNoTracking()
                .Where(l => l.UsuarioId == usuarioId && ids.Contains(l.NotificacionId))
                .Select(l => l.NotificacionId).ToListAsync(ct);
            var nuevas = ids.Except(yaLeidas).Select(id => new NotificacionLeida
            {
                UsuarioId = usuarioId, NotificacionId = id, FechaLectura = _reloj.GetUtcNow().UtcDateTime
            }).ToList();
            if (nuevas.Count == 0) return 0;

            db.NotificacionesLeidas.AddRange(nuevas);
            try
            {
                await db.SaveChangesAsync(ct);
                return nuevas.Count;
            }
            catch (DbUpdateException) when (intento < 2)
            {
                foreach (var fila in nuevas) db.Entry(fila).State = EntityState.Detached;
            }
        }
    }

    public async Task<int> ContarMiasPendientesAsync(IReadOnlyCollection<string> tipos, CancellationToken ct = default)
    {
        var lista = tipos.ToArray();
        var q = DelPerfil(await alcance.ResolverPerfilAsync(ct));
        return await Pendientes(q, await DesdeProblemaEnTecnologiaAsync(ct), DiaRd.Hoy(_reloj))
            .Where(x => lista.Contains(x.Tipo))
            .CountAsync(ct);
    }

    /// <summary>
    /// El chequeo rápido de la campana (cada 3 s con la pestaña a la vista): solo dice si llegó
    /// algo, no qué. Por eso no filtra por filial ni por pendientes: una marca que cambia por un
    /// aviso que al final no es del usuario solo cuesta una carga completa de la campana de más.
    /// - Por rol: la fecha del aviso más reciente de ese rol, leída del índice
    ///   IX_Notificaciones_Rol_Fecha (una fila). Es la fecha y no el id porque los avisos de un lote
    ///   comparten fecha: con TOP 1 por fecha el id podría alternar y parecer siempre nuevo.
    /// - Global: el id más alto (la clave primaria), que cubre todos los roles.
    /// </summary>
    public async Task<UltimaNotificacionResponse> UltimaMiaAsync(CancellationToken ct = default)
    {
        var perfil = await alcance.ResolverPerfilAsync(ct);
        var q = db.Notificaciones.AsNoTracking();
        if (perfil == PerfilAlcance.Global)
        {
            var id = await q.MaxAsync(x => (long?)x.NotificacionId, ct);
            return new UltimaNotificacionResponse(id is null ? null : $"id:{id}");
        }

        var rol = perfil switch
        {
            PerfilAlcance.Tecnologia => AvisosDeCustodia.DestinoTecnologia,
            PerfilAlcance.Transportacion => AvisosDeCustodia.DestinoTransportacion,
            PerfilAlcance.TramiteArchivo => AvisosDeCustodia.DestinoTramite,
            PerfilAlcance.Filial when users.AffiliateId.HasValue => AvisosDeCustodia.DestinoFilial,
            _ => null
        };
        if (rol is null) return new UltimaNotificacionResponse(null);

        var fecha = await q.Where(x => x.DestinatarioRol == rol)
            .OrderByDescending(x => x.FechaCreacion)
            .Select(x => (DateTime?)x.FechaCreacion)
            .FirstOrDefaultAsync(ct);
        return new UltimaNotificacionResponse(fecha is null ? null : $"f:{fecha.Value.Ticks}");
    }

    /// <summary>Los avisos que le tocan a cada perfil (ver <see cref="ListarMiasAsync"/>).</summary>
    private IQueryable<Notificacion> DelPerfil(PerfilAlcance perfil)
    {
        var filial = users.AffiliateId;
        var q = db.Notificaciones.AsNoTracking();
        return perfil switch
        {
            // Un mismo aviso se guarda una vez por área (las de custodia para la filial y
            // Transportación, el problema en la filial para Transportación y Tecnología, y las copias
            // de las áreas que el Global agregue en Configuración): le llega uno solo por evento
            // (Tipo, envío o solicitud, fecha, mensaje). El mensaje entra porque dos tickets
            // rechazados del mismo envío en la misma revisión comparten tipo, envío y fecha, y son
            // dos avisos distintos. Se prefiere la fila de un área central (la de filial solo trae
            // el mismo texto, y no dice qué filial) y, entre ellas, la de menor id, que es la del
            // área que lo emitió primero. Un aviso que quedó solo para la filial ("por recibir en la
            // filial", o uno al que el Global le dejó solo Filial) también le llega, una vez: el
            // Global ve todo lo que se crea. Todas las filas de un evento se resuelven igual (ver
            // Pendientes), así que da lo mismo cuál se muestre.
            PerfilAlcance.Global => q.Where(x => !db.Notificaciones.Any(o =>
                o.Tipo == x.Tipo && o.FechaCreacion == x.FechaCreacion
                && o.EnvioId == x.EnvioId && o.SolicitudViajeEmergenciaId == x.SolicitudViajeEmergenciaId
                && o.Mensaje == x.Mensaje
                && ((o.DestinatarioRol != AvisosDeCustodia.DestinoFilial && x.DestinatarioRol == AvisosDeCustodia.DestinoFilial)
                    || ((o.DestinatarioRol != AvisosDeCustodia.DestinoFilial || x.DestinatarioRol == AvisosDeCustodia.DestinoFilial)
                        && o.NotificacionId < x.NotificacionId)))),
            PerfilAlcance.Tecnologia => q.Where(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTecnologia),
            PerfilAlcance.Transportacion => q.Where(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTransportacion),
            PerfilAlcance.TramiteArchivo => q.Where(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTramite),
            PerfilAlcance.Filial when filial.HasValue => q.Where(x =>
                x.DestinatarioRol == AvisosDeCustodia.DestinoFilial
                && (x.Envio!.UbicacionOrigen.FilialExternaId == filial || x.Envio!.UbicacionDestino.FilialExternaId == filial)),
            _ => q.Where(_ => false)
        };
    }

    /// <summary>
    /// Desde cuándo sigue pendiente el aviso a Trámite de equipos con problema al recibir en
    /// Tecnología. Se crea cuando el envío ya quedó recibido (estado final), así que ningún trabajo
    /// posterior puede cerrarlo; sin una ventana de tiempo nunca sería pendiente y Trámite no lo
    /// vería en su campana. La ventana es HORAS_AVISO_PROBLEMA_TECNOLOGIA (Configuración → Alertas;
    /// 72 h si falta, que cubren un fin de semana largo). Se calcula antes de la consulta: así se
    /// traduce a SQL como un parámetro.
    /// </summary>
    private async Task<DateTime> DesdeProblemaEnTecnologiaAsync(CancellationToken ct)
    {
        var horas = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia,
            ParametrosSistemaPorOmision.HorasAvisoProblemaTecnologia, ct);
        return _reloj.GetUtcNow().UtcDateTime.AddHours(-horas);
    }

    /// <summary>
    /// Un aviso se cierra solo cuando deja de ser cierto; lo cierra el trabajo hecho, no un
    /// "ya lo vi":
    /// - a Trámite y Archivo, envío por recoger y envío sin recoger (alerta por tiempo): cuando sale
    ///   de RECIBIDO_TRANSPORTACION (lo recoge, aunque le falten equipos) o Tecnología abre su
    ///   recepción de respaldo (ya no se puede recoger);
    /// - a Tecnología, envío sin equipos para recoger (avisos antiguos; ya no se crean): la regla
    ///   general de abajo (se cierra cuando el envío sale de RECIBIDO_TRANSPORTACION);
    /// - a Trámite y Archivo, traslado demorado (alerta por tiempo): cuando sale de
    ///   RECIBIDO_TRAMITE_ARCHIVO (lo entrega en Tecnología o Tecnología lo recibe);
    /// - a Transportación, faltantes al recoger, y a Trámite, recepción sin Trámite: cuando
    ///   Tecnología lo recibe (RECIBIDO_TECNOLOGIA o RECIBIDO_TECNOLOGIA_INCIDENCIA);
    /// - a Transportación, entrega del chofer en la sede sin confirmar (alerta por tiempo): cuando
    ///   sale de PENDIENTE_RECEPCION_TRANSPORTACION (Transportación la confirma);
    /// - a Tecnología y a Trámite, entrega de Trámite en Tecnología sin confirmar (alerta por tiempo):
    ///   cuando sale de ENTREGADO_TECNOLOGIA (soporte la confirma);
    /// - a Trámite, equipos con problema al recibir en Tecnología: HORAS_AVISO_PROBLEMA_TECNOLOGIA
    ///   desde que se creó (el envío ya está recibido, ningún trabajo lo cierra);
    /// - a Transportación, equipos con problema al recibir del chofer en la sede: cuando Tecnología
    ///   lo recibe (RECIBIDO_TECNOLOGIA o RECIBIDO_TECNOLOGIA_INCIDENCIA);
    /// - a Tecnología, envío que la espera: cuando lo recibe (sale de ENTREGADO_TECNOLOGIA o
    ///   RECIBIDO_TRAMITE_ARCHIVO; el privado, de ESPERA_TECNOLOGIA; los viejos, de
    ///   RECIBIDO_TRANSPORTACION). El aviso de ticket rechazado por GLPI no entra en esta regla;
    /// - escaneo sin confirmar: cuando el chofer confirma o rechaza, o se entrega a otro chofer;
    /// - recepción pendiente: cuando la filial verifica los equipos;
    /// - a la filial, entrega del chofer por recibir: cuando la filial la recibe (o Transportación
    ///   la deshace);
    /// - a Transportación y Tecnología, equipos con problema al recibir en la filial:
    ///   HORAS_AVISO_PROBLEMA_TECNOLOGIA desde que se creó (el envío ya terminó);
    /// - QR vencido: cuando se vuelve a entregar, o el envío sigue su camino;
    /// - problema en el camino (o cambio de chofer rechazado): cuando Transportación decide;
    /// - faltan equipos tras un cambio de chofer: cuando el envío llega;
    /// - ticket rechazado por GLPI: cuando se valida o se corrige;
    /// - tickets sin validar (solo Global): cuando ya no queda ninguno sin validar en el envío;
    /// - GLPI responde de nuevo: cuando alguien enciende la validación;
    /// - a Transportación, viaje de emergencia solicitado: cuando Transportación agrega la filial al
    ///   plan de hoy (la solicitud queda atendida) o cuando se acaba ese día de RD.
    /// </summary>
    /// <param name="desdeProblemaEnTecnologia">Ver <see cref="DesdeProblemaEnTecnologiaAsync"/>.</param>
    /// <param name="hoyRd">Hoy en RD (<see cref="DiaRd"/>), calculado antes para que vaya a SQL como parámetro.</param>
    private IQueryable<Notificacion> Pendientes(IQueryable<Notificacion> q, DateTime desdeProblemaEnTecnologia, DateOnly hoyRd)
    {
        return q.Where(x =>
        (x.Tipo == RevisionTicketGlpi.TipoAvisoRechazo
            && x.Envio!.Equipos.Any(e => e.TicketSinValidar && e.MotivoRechazoTicket != null))
        || (x.Tipo == RevisionTicketGlpi.TipoAvisoSinValidar
            && x.Envio!.Equipos.Any(e => e.TicketSinValidar))
        || (x.Tipo == RevisionTicketGlpi.TipoAvisoGlpiResponde
            && db.ParametrosSistema.Any(p => p.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva && p.Valor == 0))
        // El envío espera a Tecnología. Es la única regla que dependía del área de la fila: ahora va
        // por el tipo, para que la copia en otra área (Configuración → Notificaciones) se resuelva
        // igual que la de Tecnología, y la copia en Tecnología de otro tipo, con la regla de su tipo.
        // Un tipo a Tecnología que no tenga regla propia (los antiguos) sigue entrando aquí.
        || ((x.Tipo == AvisosDeCustodia.TipoDisponibleParaTecnologia
                || (x.DestinatarioRol == AvisosDeCustodia.DestinoTecnologia && !TiposConReglaPropia.Contains(x.Tipo)))
            && EstadosEsperandoATecnologia.Contains(x.Envio!.EstadoEnvio.Codigo))
        // Entrega de Trámite en Tecnología sin confirmar (a Tecnología y a Trámite): hasta que
        // soporte la confirma. Su propia regla: la general de Tecnología también lo dejaría abierto
        // en RECIBIDO_TRAMITE_ARCHIVO, y la copia de Trámite no entra en ella.
        || (x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia)
        // Equipos con problema al recibir en Tecnología (a Trámite): el envío ya está recibido y nada
        // lo cierra, así que queda a la vista por tiempo (HORAS_AVISO_PROBLEMA_TECNOLOGIA).
        || (x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia
            && x.FechaCreacion >= desdeProblemaEnTecnologia)
        // Por recoger / sin recoger: hasta que Trámite lo recoge (aunque le falten equipos) o
        // Tecnología abre la recepción de respaldo.
        || ((x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite || x.Tipo == AvisosDeCustodia.TipoSinRecoger)
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTransportacion
            && !db.Recepciones.Any(r => r.EnvioId == x.EnvioId))
        || (x.Tipo == AvisosDeCustodia.TipoTrasladoDemorado
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTramiteArchivo)
        // Faltantes al recoger (a Transportación) y recepción sin Trámite (a Trámite): siguen
        // abiertos hasta que Tecnología termina de recibir.
        // Lo mismo para los equipos con problema al recibir del chofer en la sede (a Transportación).
        || ((x.Tipo == AvisosDeCustodia.TipoFaltanteEnRecogida || x.Tipo == AvisosDeCustodia.TipoRecepcionSinTramite
                || x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionSede)
            && x.Envio!.EstadoEnvio.Codigo != EstadoEnvioCodigos.RecibidoPorTecnologia
            && x.Envio!.EstadoEnvio.Codigo != EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia)
        // Entrega del chofer en la sede por recibir o sin confirmar: hasta que Transportación la confirma.
        || ((x.Tipo == AvisosDeCustodia.TipoPorRecibirEnSede || x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar)
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion)
        // Por asignar chofer: hasta que el envío sale de EN_TRANSPORTACION. Si un chofer lo devuelve
        // después, este aviso no revive (hubo un cambio de estado posterior).
        || (x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransportacion
            && !x.Envio!.HistorialEstados.Any(h => h.Fecha > x.FechaCreacion))
        || (x.Tipo == AvisosDeCustodia.TipoEscaneoSinConfirmar
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer
            && !x.Envio!.AsignacionesChofer.Any(a => a.FechaEntrega > x.FechaCreacion))
        || (x.Tipo == AvisosDeCustodia.TipoRecepcionPendiente
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial)
        // Entrega del chofer en la filial por recibir: hasta que la filial la recibe. Sin cambios de
        // estado posteriores al aviso: si Transportación deshace la entrega y el chofer la vuelve a
        // marcar, el viejo no revive (sale uno nuevo).
        || (x.Tipo == AvisosDeCustodia.TipoPorRecibirEnFilial
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial
            && !x.Envio!.HistorialEstados.Any(h => h.Fecha > x.FechaCreacion))
        // Equipos con problema al recibir en la filial (a Transportación y a Tecnología): el envío ya
        // terminó y nada lo cierra, así que queda a la vista por tiempo, como el de Tecnología.
        || (x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial
            && x.FechaCreacion >= desdeProblemaEnTecnologia)
        // Problema en el camino: hasta que Transportación decide (sigue el mismo chofer o cambia).
        // Cualquier cambio de estado posterior (sigue el mismo chofer, otro chofer) lo resuelve;
        // así un aviso viejo no revive cuando el envío vuelve a tener una incidencia.
        || (x.Tipo == AvisosDeCustodia.TipoIncidenciaEnRuta
            && x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.IncidenciaEnTransportacion
            && !x.Envio!.HistorialEstados.Any(h => h.Fecha > x.FechaCreacion))
        // Faltan equipos tras un cambio de chofer: a la vista mientras el envío siga en camino.
        || (x.Tipo == AvisosDeCustodia.TipoFaltanteEnCambio
            && (x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransito
                || x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.IncidenciaEnTransportacion
                || x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer
                || x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorChofer))
        || (x.Tipo == AvisosDeCustodia.TipoQrVencido
            && (x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnFilial
                || x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransportacion
                || x.Envio!.EstadoEnvio.Codigo == EstadoEnvioCodigos.IncidenciaEnTransportacion)
            && !x.Envio!.AsignacionesChofer.Any(a => a.FechaEntrega > x.FechaCreacion))
        // Viaje de emergencia: hasta que se atiende; si nadie lo atendió, solo el mismo día de RD.
        || (x.Tipo == AvisosDeCustodia.TipoViajeEmergencia
            && !x.SolicitudViajeEmergencia!.Atendida
            && x.SolicitudViajeEmergencia.Fecha == hoyRd));
    }

    /// <summary>
    /// Estados en los que el aviso a Tecnología sigue siendo cierto: el envío la espera. Trámite lo
    /// entregó (ENTREGADO_TECNOLOGIA) o lo trae sin haber marcado la entrega
    /// (RECIBIDO_TRAMITE_ARCHIVO, que Tecnología también puede recibir). El privado, que no pasa
    /// por Transportación ni por Trámite, la espera en ESPERA_TECNOLOGIA. RECIBIDO_TRANSPORTACION
    /// se conserva por los avisos creados antes de Trámite y Archivo: los internos nuevos ya no
    /// avisan a Tecnología al llegar a la sede.
    /// </summary>
    private static readonly string[] EstadosEsperandoATecnologia =
    [
        EstadoEnvioCodigos.EnEsperaDeTecnologia,
        EstadoEnvioCodigos.RecibidoPorTransportacion,
        EstadoEnvioCodigos.RecibidoPorTramiteArchivo,
        EstadoEnvioCodigos.EntregadoATecnologia
    ];

    /// <summary>
    /// Los tipos que se resuelven con su propia regla en <see cref="Pendientes"/>, sea cual sea el
    /// área de la fila. Fuera quedan ENVIO_DISPONIBLE_TECNOLOGIA (la regla de "el envío espera a
    /// Tecnología") y los antiguos que ya no se crean (TRAMITE_SIN_EQUIPOS_PARA_RECOGER), que a
    /// Tecnología siguen con esa regla como hasta ahora. Un tipo nuevo con regla propia va aquí.
    /// </summary>
    private static readonly string[] TiposConReglaPropia =
    [
        RevisionTicketGlpi.TipoAvisoRechazo, RevisionTicketGlpi.TipoAvisoSinValidar, RevisionTicketGlpi.TipoAvisoGlpiResponde,
        AvisosDeCustodia.TipoTecnologiaSinConfirmar, AvisosDeCustodia.TipoProblemaEnTecnologia,
        AvisosDeCustodia.TipoDisponibleParaTramite, AvisosDeCustodia.TipoSinRecoger, AvisosDeCustodia.TipoTrasladoDemorado,
        AvisosDeCustodia.TipoFaltanteEnRecogida, AvisosDeCustodia.TipoRecepcionSinTramite, AvisosDeCustodia.TipoProblemaEnRecepcionSede,
        AvisosDeCustodia.TipoPorRecibirEnSede, AvisosDeCustodia.TipoSedeSinConfirmar, AvisosDeCustodia.TipoPorAsignarChofer,
        AvisosDeCustodia.TipoEscaneoSinConfirmar, AvisosDeCustodia.TipoRecepcionPendiente, AvisosDeCustodia.TipoPorRecibirEnFilial,
        AvisosDeCustodia.TipoProblemaEnRecepcionFilial, AvisosDeCustodia.TipoIncidenciaEnRuta, AvisosDeCustodia.TipoFaltanteEnCambio,
        AvisosDeCustodia.TipoQrVencido, AvisosDeCustodia.TipoViajeEmergencia
    ];

    // Antes se cortaba con Take(100) fijo: el usuario no sabía que había más ni podía llegar a
    // ellas. Ahora el corte es una página y el total dice cuántas quedan.
    private static Task<PaginaResponse<NotificacionResponse>> PaginarAsync(
        IQueryable<Notificacion> q, ParametrosPagina pagina, CancellationToken ct) =>
        q.OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.NotificacionId)
            .PaginarAsync(pagina, x => new NotificacionResponse(x.NotificacionId, x.EnvioId, x.Envio != null ? x.Envio.NumeroEnvio : null, x.Tipo,
                x.Titulo, x.Mensaje, x.DestinatarioRol, x.FechaCreacion, true), ct);
}
