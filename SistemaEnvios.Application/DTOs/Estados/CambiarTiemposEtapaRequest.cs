namespace SistemaEnvios.Application.DTOs.Estados;

/// <summary>
/// Tiempo objetivo de una etapa (sección Tiempos por etapa de Configuración), en horas. Vacío deja
/// la etapa sin ese aviso; los dos vacíos, sin semáforo.
/// </summary>
public sealed class CambiarTiemposEtapaRequest
{
    public int? HorasAtencion { get; set; }

    /// <summary>Si vienen los dos, mayor que <see cref="HorasAtencion"/>.</summary>
    public int? HorasAtrasado { get; set; }
}
