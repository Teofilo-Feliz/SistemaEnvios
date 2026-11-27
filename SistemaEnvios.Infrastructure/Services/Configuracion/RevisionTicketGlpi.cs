using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Revisar en GLPI un ticket que entró sin validar: lo usan el botón "Validar ahora", el proceso
/// automático y "Corregir ticket", para que los tres decidan lo mismo y dejen el mismo rastro.
/// </summary>
/// <remarks>
/// Se exige lo que sostiene la política de un equipo por ticket: que exista y que no traiga más de
/// un equipo. El estado del ticket no se vuelve a exigir: el caso pudo avanzar en GLPI desde que
/// el equipo entró, y eso no hace inválido el ticket que se usó.
/// </remarks>
public static class RevisionTicketGlpi
{
    /// <summary>Aviso de la campana a Tecnología (y al Global) cuando GLPI rechaza un ticket.</summary>
    public const string TipoAvisoRechazo = "GLPI_TICKET_RECHAZADO";

    /// <summary>Aviso al Global: GLPI vuelve a responder con la validación apagada.</summary>
    public const string TipoAvisoGlpiResponde = "GLPI_RESPONDE";

    /// <summary>
    /// Aviso al Global: un envío tiene tickets que entraron sin validar. Antes lo veía cualquiera
    /// en el detalle del envío, pero solo el Global los revalida, así que solo a él le toca.
    /// </summary>
    public const string TipoAvisoSinValidar = "GLPI_TICKET_SIN_VALIDAR";

    /// <summary>Destinatario de los avisos que solo ve el perfil Global.</summary>
    public const string DestinoGlobal = "GLOBAL";

    /// <summary>
    /// Avisa al Global (no guarda) que el envío tiene tickets sin validar. Uno por envío: si ya
    /// existe, se reutiliza, porque vuelve a estar pendiente mientras quede alguno sin validar.
    /// <paramref name="envio"/> puede ser nuevo (sin id todavía); el número se lee del envío al listar.
    /// </summary>
    public static async Task AvisarSinValidarAsync(SistemaEnviosDbContext db, Envio envio, CancellationToken ct)
    {
        if (envio.EnvioId != 0 && await db.Notificaciones.AnyAsync(
                x => x.EnvioId == envio.EnvioId && x.Tipo == TipoAvisoSinValidar, ct))
            return;
        db.Notificaciones.Add(new Notificacion
        {
            Envio = envio,
            Tipo = TipoAvisoSinValidar,
            Titulo = "Tickets sin validar en GLPI",
            Mensaje = "Este envío tiene tickets que entraron sin validar en GLPI (la validación estaba apagada o GLPI no respondió). " +
                      "Revalídelos desde Configuración.",
            DestinatarioRol = DestinoGlobal,
            FechaCreacion = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Pregunta a GLPI. Éxito con Motivo null: el ticket es válido. Éxito con Motivo: GLPI lo
    /// rechazó. Fallo (ExternalService): GLPI no respondió y no se sabe nada nuevo.
    /// </summary>
    public static async Task<Result<(TicketGlpi? Ticket, string? Motivo)>> ConsultarAsync(
        IGlpiClient glpi, string numeroTicket, CancellationToken ct)
    {
        if (!int.TryParse(numeroTicket, out var id) || id <= 0)
            return Result<(TicketGlpi?, string?)>.Success((null, $"El ticket {numeroTicket} no es un número de ticket de GLPI."));

        var consulta = await glpi.ObtenerTicketAsync(id, ct);
        if (consulta.IsFailure)
            return Result<(TicketGlpi?, string?)>.Failure(
                "El sistema gestor de tickets no responde. Los tickets siguen sin validar; intente más tarde o comuníquese con Tecnología.",
                ErrorType.ExternalService);

        var ticket = consulta.Value!;
        var motivo = !ticket.Existe
            ? $"El ticket {id} no existe en la mesa de ayuda."
            : !ticket.EsUsable
                ? $"El ticket {id} tiene {ticket.Equipos.Count} equipos asociados en la mesa de ayuda y solo puede traer uno."
                : null;
        return Result<(TicketGlpi?, string?)>.Success((ticket, motivo));
    }

    /// <summary>
    /// Deja en la fila lo que respondió GLPI (no guarda). <paramref name="equipo"/> debe traer su
    /// Envio. Un rechazo se avisa en la campana una sola vez por ticket; validar quita la marca,
    /// dice quién y cuándo, y queda en el historial de Configuración.
    /// </summary>
    public static RevalidacionTicketResponse Aplicar(
        SistemaEnviosDbContext db, EnvioEquipo equipo, string? motivo, Guid usuarioId, DateTime fecha)
    {
        equipo.FechaRevisionTicket = fecha;
        if (motivo is not null)
        {
            equipo.MotivoRechazoTicket = motivo;
            if (equipo.FechaAvisoRechazoTicket is null)
            {
                equipo.FechaAvisoRechazoTicket = fecha;
                db.Notificaciones.Add(AvisoDeRechazo(equipo, motivo, fecha));
            }
            return new RevalidacionTicketResponse(equipo.EnvioEquipoId, equipo.NumeroTicket, false, motivo);
        }

        equipo.TicketSinValidar = false;
        equipo.MotivoRechazoTicket = null;
        equipo.FechaAvisoRechazoTicket = null;
        equipo.FechaValidacionTicket = fecha;
        equipo.UsuarioValidacionTicketId = usuarioId;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Glpi,
            $"Ticket {equipo.NumeroTicket} (envío {equipo.Envio.NumeroEnvio})", "Sin validar", "Validado en GLPI",
            usuarioId, fecha);
        return new RevalidacionTicketResponse(equipo.EnvioEquipoId, equipo.NumeroTicket, true, null);
    }

    /// <summary>
    /// A Tecnología, que tiene el equipo y el caso; el Global también lo ve en su campana. Se
    /// cierra solo cuando el ticket se valida o se corrige.
    /// </summary>
    private static Notificacion AvisoDeRechazo(EnvioEquipo equipo, string motivo, DateTime fecha)
    {
        var mensaje = $"El ticket {equipo.NumeroTicket} del envío {equipo.Envio.NumeroEnvio} entró sin validar y GLPI lo rechazó: " +
                      $"{motivo} Corríjalo en GLPI, o pida al administrador que corrija el número en Configuración.";
        return new Notificacion
        {
            EnvioId = equipo.EnvioId,
            Tipo = TipoAvisoRechazo,
            Titulo = "Ticket rechazado por GLPI",
            Mensaje = mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...",
            DestinatarioRol = AvisosDeCustodia.DestinoTecnologia,
            FechaCreacion = fecha
        };
    }
}
