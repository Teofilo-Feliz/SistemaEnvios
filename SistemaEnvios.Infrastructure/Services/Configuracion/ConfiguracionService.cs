using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="IConfiguracionService"/>
public sealed class ConfiguracionService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    IGlpiClient glpi,
    TimeProvider reloj) : IConfiguracionService
{
    private const string ElementoGlpi = "Validación de tickets con GLPI";
    private const string ElementoPrivado = "Transporte privado";
    private const string ElementoSonido = "Sonido de las notificaciones nuevas";
    private const string ElementoPlanDiario = "Plan del día obligatorio";
    private const string CambioSimultaneo =
        "Otro administrador cambió esta configuración mientras la editaba. Actualice e intente de nuevo.";

    /// <summary>
    /// Tope para "Validar todos". Por debajo de los 20 s que espera el navegador: lo que no alcance
    /// queda en la lista para el siguiente intento.
    /// </summary>
    private static readonly TimeSpan PresupuestoRevalidacion = TimeSpan.FromSeconds(15);

    // ───────────────────────── GLPI ─────────────────────────

    public async Task<Result<EstadoGlpiResponse>> ObtenerGlpiAsync(CancellationToken ct = default)
    {
        var interruptor = await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva)
            .Select(x => new
            {
                x.Valor,
                x.FechaModificacion,
                Nombre = db.UsuariosReferencia.Where(u => u.UsuarioExternoId == x.UsuarioModificacionId)
                    .Select(u => u.NombreCompleto).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);
        var sinValidar = await db.EnvioEquipos.CountAsync(x => x.TicketSinValidar, ct);
        var codigos = ParametrosSistemaCodigos.TiemposGlpi;
        var tiempos = (await db.ParametrosSistema.AsNoTracking()
                .Where(x => codigos.Contains(x.Codigo))
                .Select(x => new ParametroSistemaResponse(x.Codigo, x.Valor, x.Unidad, x.Minimo, x.Maximo, x.Descripcion,
                    x.FechaModificacion,
                    db.UsuariosReferencia.Where(u => u.UsuarioExternoId == x.UsuarioModificacionId)
                        .Select(u => u.NombreCompleto).FirstOrDefault()))
                .ToListAsync(ct))
            .OrderBy(x => Array.IndexOf(codigos, x.Codigo))
            .ToList();
        var activa = interruptor is null || interruptor.Valor != 0;
        return Result<EstadoGlpiResponse>.Success(new EstadoGlpiResponse(
            activa, interruptor?.FechaModificacion, interruptor?.Nombre, sinValidar, tiempos));
    }

    public async Task<Result> CambiarGlpiAsync(bool activa, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var interruptor = await db.ParametrosSistema
            .FirstOrDefaultAsync(x => x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva, ct);
        if (interruptor is null)
            return Result.Failure(
                "Falta el interruptor de GLPI en la base. Ejecute el script del módulo de Configuración.",
                ErrorType.Conflict);

        var nuevo = activa ? 1 : 0;
        if (interruptor.Valor == nuevo) return Result.Success();

        var fecha = reloj.GetUtcNow().UtcDateTime;
        db.ParametrosSistemaHistorial.Add(new ParametroSistemaHistorial
        {
            Codigo = interruptor.Codigo,
            ValorAnterior = interruptor.Valor,
            ValorNuevo = nuevo,
            UsuarioId = usuarioId,
            Fecha = fecha
        });
        interruptor.Valor = nuevo;
        interruptor.FechaModificacion = fecha;
        interruptor.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    public async Task<Result<PaginaResponse<TicketSinValidarResponse>>> ListarTicketsSinValidarAsync(
        ParametrosPaginaSimple request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure)
            return Result<PaginaResponse<TicketSinValidarResponse>>.Failure(permitido.Error!, permitido.ErrorType);

        var pagina = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.TicketSinValidar)
            .OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.EnvioEquipoId)
            .PaginarAsync(request, x => new TicketSinValidarResponse(
                x.EnvioEquipoId, x.EnvioId, x.Envio.NumeroEnvio, x.NumeroTicket,
                x.Equipo.NumeroSerie, x.Equipo.Marca, x.Equipo.Modelo,
                x.Envio.EstadoEnvio.Nombre, x.FechaCreacion, x.MotivoRechazoTicket), ct);
        return Result<PaginaResponse<TicketSinValidarResponse>>.Success(pagina);
    }

    public async Task<Result<RevalidacionTicketResponse>> RevalidarTicketAsync(int envioEquipoId, CancellationToken ct = default)
    {
        var listo = await PuedeRevalidarAsync(ct);
        if (listo.IsFailure) return Result<RevalidacionTicketResponse>.Failure(listo.Error!, listo.ErrorType);
        var usuarioId = usuario.UserId!.Value;

        var equipo = await db.EnvioEquipos.Include(x => x.Envio)
            .FirstOrDefaultAsync(x => x.EnvioEquipoId == envioEquipoId, ct);
        if (equipo is null)
            return Result<RevalidacionTicketResponse>.Failure("El equipo del envío no existe.", ErrorType.NotFound);
        if (!equipo.TicketSinValidar)
            return Result<RevalidacionTicketResponse>.Success(
                new RevalidacionTicketResponse(equipo.EnvioEquipoId, equipo.NumeroTicket, true, null));

        var revision = await RevisarEnGlpiAsync(equipo, usuarioId, reloj.GetUtcNow().UtcDateTime, ct);
        if (revision.IsFailure) return revision;
        var guardado = await GuardarAsync(ct);
        return guardado.IsFailure
            ? Result<RevalidacionTicketResponse>.Failure(guardado.Error!, guardado.ErrorType)
            : revision;
    }

    public async Task<Result<IReadOnlyList<RevalidacionTicketResponse>>> RevalidarTodosAsync(CancellationToken ct = default)
    {
        var listo = await PuedeRevalidarAsync(ct);
        if (listo.IsFailure) return Result<IReadOnlyList<RevalidacionTicketResponse>>.Failure(listo.Error!, listo.ErrorType);
        var usuarioId = usuario.UserId!.Value;

        var pendientes = await db.EnvioEquipos.Include(x => x.Envio)
            .Where(x => x.TicketSinValidar)
            .OrderBy(x => x.EnvioEquipoId)
            .Take(ParametrosPagina.TamanoMaximo)
            .ToListAsync(ct);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(PresupuestoRevalidacion);
        var fecha = reloj.GetUtcNow().UtcDateTime;
        List<RevalidacionTicketResponse> resultados = [];
        string? interrupcion = null;
        foreach (var equipo in pendientes)
        {
            try
            {
                var revision = await RevisarEnGlpiAsync(equipo, usuarioId, fecha, limite.Token);
                if (revision.IsFailure)
                {
                    // GLPI no responde: no tiene sentido seguir preguntando por los demás.
                    interrupcion = revision.Error;
                    break;
                }
                resultados.Add(revision.Value!);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                break;
            }
        }

        if (resultados.Count > 0)
        {
            var guardado = await GuardarAsync(ct);
            if (guardado.IsFailure)
                return Result<IReadOnlyList<RevalidacionTicketResponse>>.Failure(guardado.Error!, guardado.ErrorType);
        }
        if (resultados.Count == 0 && interrupcion is not null)
            return Result<IReadOnlyList<RevalidacionTicketResponse>>.Failure(interrupcion, ErrorType.ExternalService);
        return Result<IReadOnlyList<RevalidacionTicketResponse>>.Success(resultados);
    }

    private async Task<Result> PuedeRevalidarAsync(CancellationToken ct)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is null)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (!await ValidacionGlpi.EstaActivaAsync(db, ct))
            return Result.Failure(
                "La validación con GLPI está apagada. Enciéndala para poder revalidar los tickets.",
                ErrorType.Conflict);
        return Result.Success();
    }

    /// <summary>Pregunta a GLPI y deja el resultado en la fila (sin guardar). Ver <see cref="RevisionTicketGlpi"/>.</summary>
    private async Task<Result<RevalidacionTicketResponse>> RevisarEnGlpiAsync(
        EnvioEquipo equipo, Guid usuarioId, DateTime fecha, CancellationToken ct)
    {
        var consulta = await RevisionTicketGlpi.ConsultarAsync(glpi, equipo.NumeroTicket, ct);
        if (consulta.IsFailure) return Result<RevalidacionTicketResponse>.Failure(consulta.Error!, consulta.ErrorType);
        return Result<RevalidacionTicketResponse>.Success(
            RevisionTicketGlpi.Aplicar(db, equipo, consulta.Value.Motivo, usuarioId, fecha));
    }

    /// <remarks>
    /// Es la salida para un ticket que GLPI rechazó cuando el envío ya salió de la filial: ahí la
    /// edición normal del equipo ya no está disponible. El número nuevo se comprueba en GLPI antes
    /// de guardarse (por eso exige la validación encendida), y las continuaciones del caso —que
    /// repiten el ticket de la apertura— se corrigen con él.
    /// </remarks>
    public async Task<Result<RevalidacionTicketResponse>> CorregirTicketAsync(
        int envioEquipoId, CorregirTicketRequest request, CancellationToken ct = default)
    {
        var listo = await PuedeRevalidarAsync(ct);
        if (listo.IsFailure) return Result<RevalidacionTicketResponse>.Failure(listo.Error!, listo.ErrorType);
        var usuarioId = usuario.UserId!.Value;

        var ticket = request.NumeroTicket?.Trim() ?? "";
        if (!NumeroTicket.EsValido(ticket))
            return Result<RevalidacionTicketResponse>.Failure(NumeroTicket.MensajeFormato, ErrorType.Validation);

        var equipo = await db.EnvioEquipos.Include(x => x.Envio).Include(x => x.Equipo)
            .FirstOrDefaultAsync(x => x.EnvioEquipoId == envioEquipoId, ct);
        if (equipo is null)
            return Result<RevalidacionTicketResponse>.Failure("El equipo del envío no existe.", ErrorType.NotFound);
        if (!equipo.TicketSinValidar)
            return Result<RevalidacionTicketResponse>.Failure("Este ticket ya está validado.", ErrorType.Conflict);
        if (equipo.EnvioEquipoOrigenId is not null)
            return Result<RevalidacionTicketResponse>.Failure(
                "El ticket de un equipo devuelto es el del caso que lo abrió; corríjalo en el envío de ida.", ErrorType.Conflict);
        if (ticket == equipo.NumeroTicket)
            return Result<RevalidacionTicketResponse>.Failure(
                "Es el mismo número. Para comprobarlo de nuevo use «Validar ahora».", ErrorType.Validation);
        if (await db.EnvioEquipos.AnyAsync(
                x => x.EnvioEquipoOrigenId == null && x.NumeroTicket == ticket && x.EnvioEquipoId != envioEquipoId, ct))
            return Result<RevalidacionTicketResponse>.Failure(
                $"El ticket {ticket} ya se usó para abrir otro caso.", ErrorType.Conflict);

        var consulta = await RevisionTicketGlpi.ConsultarAsync(glpi, ticket, ct);
        if (consulta.IsFailure) return Result<RevalidacionTicketResponse>.Failure(consulta.Error!, consulta.ErrorType);
        if (consulta.Value.Motivo is not null)
            return Result<RevalidacionTicketResponse>.Failure(consulta.Value.Motivo, ErrorType.Validation);
        var deOtro = await DeOtroEquipoAsync(consulta.Value.Ticket!, equipo.Equipo.NumeroSerie, ct);
        if (deOtro is not null) return Result<RevalidacionTicketResponse>.Failure(deOtro, ErrorType.Validation);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var anterior = equipo.NumeroTicket;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Glpi,
            $"Número de ticket del envío {equipo.Envio.NumeroEnvio}", anterior, ticket, usuarioId, fecha);
        equipo.NumeroTicket = ticket;
        equipo.FechaModificacion = fecha;
        equipo.UsuarioModificacionId = usuarioId;
        foreach (var continuacion in await db.EnvioEquipos.Where(x => x.EnvioEquipoOrigenId == envioEquipoId).ToListAsync(ct))
            continuacion.NumeroTicket = ticket;
        var resultado = RevisionTicketGlpi.Aplicar(db, equipo, null, usuarioId, fecha);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result<RevalidacionTicketResponse>.Success(resultado);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<RevalidacionTicketResponse>.Failure(CambioSimultaneo, ErrorType.Conflict);
        }
        catch (DbUpdateException)
        {
            return Result<RevalidacionTicketResponse>.Failure($"El ticket {ticket} ya se usó para abrir otro caso.", ErrorType.Conflict);
        }
    }

    /// <summary>
    /// Solo rechaza la contradicción demostrada: que en GLPI el ticket sea de una máquina con otro
    /// serial. Si no se puede comparar (sin equipo, sin serial, GLPI no contesta), pasa.
    /// </summary>
    private async Task<string?> DeOtroEquipoAsync(TicketGlpi ticket, string? numeroSerie, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(numeroSerie) || ticket.EquipoUnico is not { } item) return null;
        var enGlpi = await glpi.ObtenerEquipoAsync(item.ItemType, item.ItemsId, ct);
        var serial = enGlpi.IsSuccess ? enGlpi.Value?.Serial : null;
        return string.IsNullOrWhiteSpace(serial) || string.Equals(serial.Trim(), numeroSerie.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : $"Ese ticket es de otro equipo en la mesa de ayuda (serial {serial}).";
    }

    // ───────────────────────── Transporte privado ─────────────────────────

    public async Task<Result<EstadoTransportePrivadoResponse>> ObtenerTransportePrivadoAsync(CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure)
            return Result<EstadoTransportePrivadoResponse>.Failure(permitido.Error!, permitido.ErrorType);

        var tipo = await db.TiposTransporte.AsNoTracking()
            .Where(x => x.Codigo == TiposTransporteCodigos.Privado)
            .Select(x => new
            {
                x.Activo,
                x.Nombre,
                x.FechaModificacion,
                ModificadoPor = db.UsuariosReferencia.Where(u => u.UsuarioExternoId == x.UsuarioModificacionId)
                    .Select(u => u.NombreCompleto).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);
        if (tipo is null)
            return Result<EstadoTransportePrivadoResponse>.Success(
                new EstadoTransportePrivadoResponse(false, false, null, 0, null, null));

        var enCurso = await db.Transportes.CountAsync(
            x => x.TipoTransporte.Codigo == TiposTransporteCodigos.Privado && !x.Envio.EstadoEnvio.EsFinal, ct);
        return Result<EstadoTransportePrivadoResponse>.Success(new EstadoTransportePrivadoResponse(
            true, tipo.Activo, tipo.Nombre, enCurso, tipo.FechaModificacion, tipo.ModificadoPor));
    }

    public async Task<Result> CambiarTransportePrivadoAsync(bool activo, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var tipo = await db.TiposTransporte.FirstOrDefaultAsync(x => x.Codigo == TiposTransporteCodigos.Privado, ct);
        if (tipo is null) return Result.Failure("No existe el tipo de transporte privado.", ErrorType.NotFound);
        if (tipo.Activo == activo) return Result.Success();

        CambiarActivoPrivado(db, tipo, activo, usuarioId, reloj.GetUtcNow().UtcDateTime);
        return await GuardarAsync(ct);
    }

    /// <summary>
    /// Lo usan Configuración y el catálogo de transportes (cuando el Global lo cambia desde allí),
    /// para que el historial quede igual venga de donde venga. No guarda.
    /// </summary>
    internal static void CambiarActivoPrivado(SistemaEnviosDbContext db, TipoTransporte tipo, bool activo, Guid usuarioId, DateTime fecha)
    {
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TransportePrivado, ElementoPrivado,
            RegistroConfiguracion.Activo(tipo.Activo), RegistroConfiguracion.Activo(activo), usuarioId, fecha);
        tipo.Activo = activo;
        tipo.FechaModificacion = fecha;
        tipo.UsuarioModificacionId = usuarioId;
    }

    // ───────────────────────── Historial ─────────────────────────

    /// <remarks>
    /// Junta dos registros: el de los parámetros (tiempos de alertas e interruptor de GLPI), que ya
    /// existía, y CambiosConfiguracion (el resto). Ver <see cref="ConsultaHistorialConfiguracion"/>.
    /// </remarks>
    public async Task<Result<PaginaResponse<CambioConfiguracionResponse>>> ListarHistorialAsync(
        ConsultarHistorialConfiguracionRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure)
            return Result<PaginaResponse<CambioConfiguracionResponse>>.Failure(permitido.Error!, permitido.ErrorType);

        var seccion = string.IsNullOrWhiteSpace(request.Seccion) ? null : request.Seccion.Trim().ToUpperInvariant();
        if (seccion is not null && !SeccionesConfiguracion.Todas.Contains(seccion))
            return Result<PaginaResponse<CambioConfiguracionResponse>>.Failure("La sección no existe.", ErrorType.Validation);

        // Una sola consulta: la base junta las dos tablas, ordena y entrega solo esta página.
        var consulta = ConsultaHistorialConfiguracion.Construir(db, seccion);
        var total = await consulta.CountAsync(ct);
        List<FilaHistorialConfiguracion> pagina = total == 0
            ? []
            : await consulta.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id)
                .Skip(request.Salto).Take(request.TamanoNormalizado)
                .ToListAsync(ct);

        // El texto legible solo para las filas de esta página.
        var codigos = pagina.Where(x => x.Codigo is not null).Select(x => x.Codigo!).Distinct().ToList();
        var parametros = await db.ParametrosSistema.AsNoTracking()
            .Where(x => codigos.Contains(x.Codigo))
            .ToDictionaryAsync(x => x.Codigo, x => new { x.Unidad, x.Descripcion }, ct);
        var ids = pagina.Select(x => x.UsuarioId).Distinct().ToList();
        var nombres = await db.UsuariosReferencia.AsNoTracking()
            .Where(u => ids.Contains(u.UsuarioExternoId))
            .ToDictionaryAsync(u => u.UsuarioExternoId, u => u.NombreCompleto, ct);
        // Lo que hace el proceso automático (revalidar tickets) queda a nombre del sistema.
        nombres.TryAdd(UsuarioSistema.Id, "Sistema (automático)");

        var items = pagina.Select(x => Legible(x, parametros.GetValueOrDefault(x.Codigo ?? "")?.Unidad,
                parametros.GetValueOrDefault(x.Codigo ?? "")?.Descripcion, nombres.GetValueOrDefault(x.UsuarioId)))
            .ToList();
        return Result<PaginaResponse<CambioConfiguracionResponse>>.Success(
            PaginaResponse<CambioConfiguracionResponse>.Crear(items, request, total));
    }

    /// <summary>Una fila del historial como la lee la gente.</summary>
    private static CambioConfiguracionResponse Legible(
        FilaHistorialConfiguracion x, string? unidad, string? descripcion, string? usuario)
    {
        if (x.Codigo is null)
            return new CambioConfiguracionResponse(x.Seccion, x.Elemento ?? "", x.Anterior, x.Nuevo, x.Fecha, usuario);
        if (x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva)
            return new CambioConfiguracionResponse(x.Seccion, ElementoGlpi,
                ValidacionGlpi.Texto(x.NumeroAnterior ?? 0), ValidacionGlpi.Texto(x.NumeroNuevo ?? 0), x.Fecha, usuario);
        // El sonido y el plan del día son interruptores, no números: "Encendido" / "Apagado", no "1 sí/no".
        if (x.Codigo == ParametrosSistemaCodigos.SonidoNotificacionesActivo)
            return new CambioConfiguracionResponse(x.Seccion, ElementoSonido,
                TextoSonido(x.NumeroAnterior), TextoSonido(x.NumeroNuevo), x.Fecha, usuario);
        if (x.Codigo == ParametrosSistemaCodigos.PlanDiarioRequerido)
            return new CambioConfiguracionResponse(x.Seccion, ElementoPlanDiario,
                TextoSonido(x.NumeroAnterior), TextoSonido(x.NumeroNuevo), x.Fecha, usuario);
        return new CambioConfiguracionResponse(x.Seccion, descripcion ?? x.Codigo,
            $"{x.NumeroAnterior} {unidad}".Trim(), $"{x.NumeroNuevo} {unidad}".Trim(), x.Fecha, usuario);
    }

    private static string TextoSonido(int? valor) => valor is 0 ? "Apagado" : "Encendido";

    private async Task<Result> GuardarAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(CambioSimultaneo, ErrorType.Conflict);
        }
    }
}
