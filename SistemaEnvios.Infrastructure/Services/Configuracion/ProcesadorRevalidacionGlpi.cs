using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>Lo que hizo una vuelta del proceso.</summary>
public sealed record ResultadoRevalidacionGlpi(int Validados, int Rechazados, bool GlpiNoResponde, bool AvisoGlpiResponde)
{
    public bool HuboActividad => Validados + Rechazados > 0 || AvisoGlpiResponde;
}

/// <summary>
/// Lo que pasa con los tickets que entraron sin validar cuando GLPI vuelve:
/// - Con la validación encendida, los valida por lotes. Los rechazados quedan marcados con el motivo
///   y se avisa a Tecnología una sola vez; se vuelven a probar cada DIAS_REVALIDACION_RECHAZO_GLPI
///   días (uno si falta el parámetro), por si los corrigieron en GLPI.
/// - Con la validación apagada, pregunta si GLPI ya responde y se lo avisa al Global una vez por
///   cada vez que se apagó. No la enciende: eso lo decide una persona.
/// Nunca toca el flujo del envío.
/// </summary>
/// <remarks>
/// Cada ticket se guarda por separado: si otra instancia del API o una persona lo validó en ese
/// momento, el RowVersion lo detecta y aquí simplemente se omite.
/// </remarks>
public sealed class ProcesadorRevalidacionGlpi(
    SistemaEnviosDbContext db,
    IGlpiClient glpi,
    TimeProvider reloj,
    ILogger<ProcesadorRevalidacionGlpi> log)
{
    /// <summary>Tickets por vuelta. Acota lo que se le pide a GLPI de una vez.</summary>
    public const int Lote = 50;

    /// <summary>Ticket para preguntar si GLPI responde. Da igual si existe: un 404 también es respuesta.</summary>
    private const int TicketDePrueba = 1;

    public async Task<ResultadoRevalidacionGlpi> RevisarAsync(CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        if (!await ValidacionGlpi.EstaActivaAsync(db, ct))
            return await VigilarRegresoAsync(ahora, ct);

        // Un rechazo vigente se vuelve a preguntar pasados DIAS_REVALIDACION_RECHAZO_GLPI días
        // (Configuración → GLPI; uno si falta el parámetro).
        var diasEspera = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi,
            ParametrosSistemaPorOmision.DiasRevalidacionRechazoGlpi, ct);
        var limiteRechazo = ahora.AddDays(-diasEspera);
        var pendientes = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.TicketSinValidar
                && (x.MotivoRechazoTicket == null || x.FechaRevisionTicket == null || x.FechaRevisionTicket <= limiteRechazo))
            .OrderBy(x => x.FechaRevisionTicket ?? DateTime.MinValue).ThenBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId)
            .Take(Lote)
            .ToListAsync(ct);

        int validados = 0, rechazados = 0;
        foreach (var id in pendientes)
        {
            db.ChangeTracker.Clear();
            var equipo = await db.EnvioEquipos.Include(x => x.Envio)
                .FirstOrDefaultAsync(x => x.EnvioEquipoId == id && x.TicketSinValidar, ct);
            if (equipo is null) continue;

            var consulta = await RevisionTicketGlpi.ConsultarAsync(glpi, equipo.NumeroTicket, ct);
            if (consulta.IsFailure)
            {
                // GLPI no responde: no tiene sentido seguir preguntando. Se intenta en la siguiente vuelta.
                log.LogInformation("Revalidación GLPI: GLPI no responde; se reintenta en la siguiente vuelta.");
                return new ResultadoRevalidacionGlpi(validados, rechazados, true, false);
            }

            var resultado = RevisionTicketGlpi.Aplicar(db, equipo, consulta.Value.Motivo, UsuarioSistema.Id, ahora);
            try
            {
                await db.SaveChangesAsync(ct);
                if (resultado.Validado) validados++; else rechazados++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Alguien lo cambió en este momento; lo que hizo esa persona manda.
            }
        }
        return new ResultadoRevalidacionGlpi(validados, rechazados, false, false);
    }

    private async Task<ResultadoRevalidacionGlpi> VigilarRegresoAsync(DateTime ahora, CancellationToken ct)
    {
        var interruptor = await db.ParametrosSistema.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva, ct);
        if (interruptor is null) return new ResultadoRevalidacionGlpi(0, 0, false, false);

        // Un aviso por cada vez que se apagó: si ya se avisó después de apagarla, no se repite.
        var apagadaDesde = interruptor.FechaModificacion ?? DateTime.MinValue;
        if (await db.Notificaciones.AnyAsync(
                x => x.Tipo == RevisionTicketGlpi.TipoAvisoGlpiResponde && x.FechaCreacion >= apagadaDesde, ct))
            return new ResultadoRevalidacionGlpi(0, 0, false, false);

        var prueba = await glpi.ObtenerTicketAsync(TicketDePrueba, ct);
        if (prueba.IsFailure) return new ResultadoRevalidacionGlpi(0, 0, true, false);

        var pendientes = await db.EnvioEquipos.CountAsync(x => x.TicketSinValidar, ct);
        db.Notificaciones.Add(new Notificacion
        {
            EnvioId = null,
            Tipo = RevisionTicketGlpi.TipoAvisoGlpiResponde,
            Titulo = "GLPI responde de nuevo",
            Mensaje = "La mesa de ayuda vuelve a responder. Puede encender la validación de tickets en Configuración → GLPI" +
                      (pendientes > 0
                          ? $"; los {pendientes} ticket(s) que entraron sin validar se comprobarán solos."
                          : "."),
            DestinatarioRol = RevisionTicketGlpi.DestinoGlobal,
            FechaCreacion = ahora
        });
        await db.SaveChangesAsync(ct);
        log.LogInformation("Revalidación GLPI: GLPI responde con la validación apagada; se avisó al Global.");
        return new ResultadoRevalidacionGlpi(0, 0, false, true);
    }
}
