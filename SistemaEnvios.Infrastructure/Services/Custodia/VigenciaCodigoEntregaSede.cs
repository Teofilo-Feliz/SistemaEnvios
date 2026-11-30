using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Cuánto sirven el QR y el código corto de la entrega en la sede. Una sola regla para el chofer
/// (que los muestra y los renueva) y para Transportación (que los lee): si no coincidieran, uno
/// vería vigente lo que el otro ya da por vencido.
/// </summary>
public static class VigenciaCodigoEntregaSede
{
    /// <summary>Lo que trae el script de custodia para HORAS_VENCIMIENTO_QR, si el parámetro aún no está.</summary>
    public const int HorasPorOmision = 24;

    /// <summary>
    /// El mismo parámetro que el QR de entrega al chofer. Si falta en la base, el valor del script,
    /// para no dejar al chofer sin poder entregar.
    /// </summary>
    public static async Task<int> HorasAsync(SistemaEnviosDbContext db, CancellationToken ct) =>
        await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == ParametrosSistemaCodigos.HorasVencimientoQr)
            .Select(x => (int?)x.Valor).FirstOrDefaultAsync(ct) ?? HorasPorOmision;

    /// <summary>Hasta cuándo valen, contando desde <c>FechaCodigoEntregaSede</c>.</summary>
    public static DateTime VenceEn(DateTime desde, int horas) => desde.AddHours(horas);

    /// <summary>Vigente solo antes del vencimiento: en el instante exacto ya no vale.</summary>
    public static bool Vigente(DateTime desde, int horas, DateTime ahora) => VenceEn(desde, horas) > ahora;
}
