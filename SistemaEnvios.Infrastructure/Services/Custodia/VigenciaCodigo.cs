using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Cuánto sirve cada QR o código corto del sistema. Cada uno tiene su parámetro en minutos
/// (sección Códigos QR de Configuración): el QR de entrega al chofer
/// (<c>MIN_VENCIMIENTO_QR_CHOFER</c>), el código del chofer en la sede
/// (<c>MIN_VENCIMIENTO_CODIGO_SEDE</c>) y el de Trámite en Tecnología
/// (<c>MIN_VENCIMIENTO_CODIGO_TECNOLOGIA</c>). Una sola regla para quien muestra el código y para
/// quien lo lee: si no coincidieran, uno vería vigente lo que el otro ya da por vencido.
/// </summary>
/// <remarks>
/// Cada código guarda su vencimiento al generarse (<c>VenceQr</c>, <c>VenceCodigoEntregaSede</c>,
/// <c>VenceCodigoEntrega</c>): un cambio del parámetro vale para los códigos que se generen desde
/// entonces y no alarga ni acorta los que ya están en un teléfono. Las filas de antes de esas
/// columnas no lo tienen: para ellas se cuenta desde su fecha con el valor vigente
/// (<see cref="Vence(DateTime?, DateTime?, int)"/>).
/// </remarks>
public static class VigenciaCodigo
{
    /// <summary>24 horas: lo que trae el script si el parámetro aún no está en la base.</summary>
    public const int MinutosPorOmision = 1440;

    /// <summary>
    /// El valor vigente del parámetro. Si falta en la base, el del script, para no dejar a nadie
    /// sin poder entregar por un despliegue a medias.
    /// </summary>
    public static async Task<int> MinutosAsync(SistemaEnviosDbContext db, string codigoParametro, CancellationToken ct) =>
        await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == codigoParametro)
            .Select(x => (int?)x.Valor).FirstOrDefaultAsync(ct) ?? MinutosPorOmision;

    /// <summary>Hasta cuándo vale un código generado en <paramref name="desde"/>.</summary>
    public static DateTime VenceEn(DateTime desde, int minutos) => desde.AddMinutes(minutos);

    /// <summary>
    /// El vencimiento guardado; si la fila es de antes de guardarlo, su fecha más los minutos
    /// vigentes. Null si no hay ni lo uno ni lo otro (no hay código).
    /// </summary>
    public static DateTime? Vence(DateTime? guardado, DateTime? desde, int minutos) =>
        guardado ?? (desde is DateTime d ? VenceEn(d, minutos) : null);

    /// <summary>Vigente solo antes del vencimiento: en el instante exacto ya no vale.</summary>
    public static bool Vigente(DateTime vence, DateTime ahora) => vence > ahora;

    /// <summary>Vigente si hay vencimiento y todavía no llegó.</summary>
    public static bool Vigente(DateTime? vence, DateTime ahora) => vence is DateTime v && Vigente(v, ahora);

    /// <summary>
    /// Los minutos como los lee la gente en un aviso: "30 min", "2 h", "1 h 30 min", "1 día".
    /// </summary>
    public static string Texto(int minutos)
    {
        if (minutos > 0 && minutos % 1440 == 0)
        {
            var dias = minutos / 1440;
            return dias == 1 ? "1 día" : $"{dias} días";
        }
        if (minutos < 60) return $"{minutos} min";
        var horas = minutos / 60;
        var resto = minutos % 60;
        return resto == 0 ? $"{horas} h" : $"{horas} h {resto} min";
    }
}
