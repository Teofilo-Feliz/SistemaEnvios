namespace SistemaEnvios.Domain.Enums;

/// <summary>
/// Un movimiento del inventario: AsignacionesEquipo.Accion y PendientesSincronizacionGlpi.Operacion
/// (tinyint). La cola de GLPI nunca lleva <see cref="CargaInicial"/>.
/// </summary>
public enum AccionInventarioEnum : byte
{
    /// <summary>La asignación que dejó el script 20261201_AsignacionEquipos.sql.</summary>
    CargaInicial = 1,
    /// <summary>Tecnología registró el equipo.</summary>
    Alta = 2,
    /// <summary>Tecnología asignó el equipo a una filial (con su envío).</summary>
    Asignacion = 3,
    /// <summary>El equipo dejó de ser de la filial y quedó sin filial.</summary>
    QuitarDeFilial = 4,
    /// <summary>El equipo salió del inventario.</summary>
    Baja = 5
}
