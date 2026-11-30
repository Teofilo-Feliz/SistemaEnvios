using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// "Sin equipos para recoger": Trámite y Archivo ya intentó recogerlo (hay un FALTANTE_EN_RECOGIDA)
/// y faltaron todos sus equipos, así que el envío se quedó en Transportación sin nada que llevar.
/// Una sola definición para la bandeja de Trámite, la alerta de envío sin recoger, los avisos
/// pendientes de Trámite y la lista de envíos de Tecnología.
/// </summary>
internal static class SinEquiposParaRecoger
{
    /// <summary>
    /// Los envíos sin equipos para recoger, como consulta: se compone dentro de otra (avisos
    /// pendientes, la lista de envíos) y se traduce a una subconsulta, sin ir a la base aparte.
    /// </summary>
    public static IQueryable<int> Ids(SistemaEnviosDbContext db) => db.Envios
        .Where(x => db.EventosCustodia.Any(ev => ev.EnvioId == x.EnvioId && ev.Tipo == TiposEventoCustodia.FaltanteEnRecogida)
            && x.Equipos.Any()
            && x.Equipos.All(e => db.Incidencias.Any(i => i.EnvioEquipoId == e.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante)))
        .Select(x => x.EnvioId);

    /// <returns>De los envíos indicados, los que están sin equipos para recoger.</returns>
    public static async Task<HashSet<int>> EntreAsync(SistemaEnviosDbContext db, IReadOnlyCollection<int> envioIds, CancellationToken ct) =>
        (await Ids(db).Where(id => envioIds.Contains(id)).ToListAsync(ct)).ToHashSet();
}
