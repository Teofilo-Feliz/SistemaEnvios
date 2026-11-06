using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Validación de un tipo de incidencia contra el catálogo: que exista, esté activo y, si se pide,
/// sea del ámbito correcto. Sustituye a la lista fija que había en el código.
/// </summary>
internal static class CatalogoTiposIncidencia
{
    /// <returns>El tipo, o null si no existe, está inactivo o no es del ámbito pedido.</returns>
    public static async Task<TipoIncidencia?> BuscarActivoAsync(
        SistemaEnviosDbContext db, string? codigo, string? ambito, CancellationToken ct)
    {
        var normalizado = codigo?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalizado)) return null;
        return await db.TiposIncidencia.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codigo == normalizado && x.Activo && (ambito == null || x.Ambito == ambito), ct);
    }
}
