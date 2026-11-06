namespace SistemaEnvios.Application.DTOs.Incidencias;

public sealed class CrearIncidenciaRequest
{
    public int EnvioId { get; init; }
    public int? EnvioEquipoId { get; init; }
    public int? TransporteId { get; init; }
    public string Descripcion { get; init; } = null!;

    /// <summary>
    /// Código del catálogo TiposIncidencia. Obligatorio si la incidencia es de un equipo (tipo "por
    /// equipo"); opcional en las generales del envío.
    /// </summary>
    public string? Tipo { get; init; }
}
