using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Una fila del historial de la asignación de un equipo a una filial (dbo.AsignacionesEquipo).
/// Solo se agregan filas, nunca se editan.
/// </summary>
/// <remarks>
/// <see cref="UbicacionAnteriorId"/> y <see cref="UbicacionNuevaId"/> son la filial asignada antes
/// y después del movimiento (NULL = sin filial). En la carga inicial <see cref="UsuarioId"/> es
/// 00000000-0000-0000-0000-000000000000.
/// </remarks>
public sealed class AsignacionEquipo
{
    public int AsignacionEquipoId { get; set; }
    public int EquipoId { get; set; }
    public int? UbicacionAnteriorId { get; set; }
    public int? UbicacionNuevaId { get; set; }
    public AccionInventarioEnum Accion { get; set; }
    public string? Motivo { get; set; }

    /// <summary>El envío creado al asignar.</summary>
    public int? EnvioId { get; set; }

    public Guid UsuarioId { get; set; }
    public DateTime Fecha { get; set; }

    public Equipo Equipo { get; set; } = null!;
    public Ubicacion? UbicacionAnterior { get; set; }
    public Ubicacion? UbicacionNueva { get; set; }
    public Envio? Envio { get; set; }
}
