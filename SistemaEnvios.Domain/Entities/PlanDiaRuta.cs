namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Una filial en la ruta del día de un chofer. Clave (PlanDiaChoferId, UbicacionId). Al editar la
/// ruta se agregan las nuevas y se quitan las que ya no van; las que quedan conservan su auditoría.
/// </summary>
public sealed class PlanDiaRuta
{
    public int PlanDiaChoferId { get; set; }
    public int UbicacionId { get; set; }

    /// <summary>La filial se agregó como viaje de emergencia.</summary>
    public bool EsEmergencia { get; set; }
    public DateTime FechaCreacion { get; set; }
    public Guid? UsuarioCreacionId { get; set; }

    public PlanDiaChofer Plan { get; set; } = null!;
    public Ubicacion Ubicacion { get; set; } = null!;
}
