using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Qué equipos están físicamente donde dice su ubicación. La ubicación se mueve al recibir el
/// envío en el destino, no al salir: mientras viaja, el equipo sigue "en" su origen en la base.
/// </summary>
public static class PresenciaDeEquipos
{
    /// <summary>Quita los que van en un envío que ya salió de su origen (con el chofer o más allá).</summary>
    public static IQueryable<Equipo> SoloLosPresentes(this IQueryable<Equipo> query, SistemaEnviosDbContext db) =>
        query.Where(x => !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
            && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo)));
}
