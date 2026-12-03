using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

/// <summary>
/// Si un chofer tiene envíos a su cargo. La comparten el catálogo de choferes (desactivarlo,
/// cambiar su código o su usuario) y el plan del día ("Terminó su ruta").
/// </summary>
public static class ChoferesACargo
{
    /// <summary>
    /// Entregas pendientes o confirmadas que todavía no terminaron. Incluye la del chofer anterior
    /// en un cambio en ruta pendiente: está inactiva (el índice admite una sola activa) pero sigue
    /// respondiendo, y vuelve a activarse si el nuevo no lo recibe.
    /// </summary>
    public static Task<bool> TieneAsync(SistemaEnviosDbContext db, int choferInternoId, CancellationToken ct) =>
        db.AsignacionesChofer.AnyAsync(a => a.ChoferInternoId == choferInternoId
            && (a.Activa || (a.Resultado == ResultadoAsignacionChoferEnum.Reemplazada && a.FechaFin == null)), ct);
}
