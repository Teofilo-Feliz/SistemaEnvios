namespace SistemaEnvios.Application.DTOs.Estados;

/// <summary>
/// Nombre y descripción de un estado (sección Nombres de los estados de Configuración). El código,
/// las transiciones, si es final o activo y el color no se cambian aquí: el flujo decide por el código.
/// </summary>
public sealed class RenombrarEstadoRequest
{
    public string? Nombre { get; set; }

    /// <summary>Vacía la deja sin descripción.</summary>
    public string? Descripcion { get; set; }
}
