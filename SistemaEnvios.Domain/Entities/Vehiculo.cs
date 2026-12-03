using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Vehículo de la institución con que sale un chofer. Se deshabilita, no se borra, para conservar
/// el historial de los envíos que viajaron en él.
/// </summary>
public sealed class Vehiculo : AuditoriaEntitie
{
    public int VehiculoId { get; set; }

    /// <summary>Única; se guarda normalizada con <c>PlacaVehiculo.Normalizar</c> (sin espacios, mayúsculas).</summary>
    public string Placa { get; set; } = null!;
    public string Marca { get; set; } = null!;
    public string Modelo { get; set; } = null!;
    public string Color { get; set; } = null!;
    public TipoVehiculoEnum Tipo { get; set; }
    public bool Activo { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
