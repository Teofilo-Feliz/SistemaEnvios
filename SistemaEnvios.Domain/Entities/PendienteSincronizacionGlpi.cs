using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un cambio del inventario por replicar en GLPI (dbo.PendientesSincronizacionGlpi). Se escribe en
/// la misma transacción que el cambio del equipo; este proyecto solo llena la cola, no la procesa.
/// </summary>
public sealed class PendienteSincronizacionGlpi
{
    public long PendienteSincronizacionGlpiId { get; set; }
    public int EquipoId { get; set; }

    /// <summary>Alta, Asignacion, QuitarDeFilial o Baja (nunca CargaInicial).</summary>
    public AccionInventarioEnum Operacion { get; set; }

    /// <summary>JSON con lo necesario para replicar el cambio en GLPI.</summary>
    public string Datos { get; set; } = null!;

    public EstadoSincronizacionGlpiEnum Estado { get; set; } = EstadoSincronizacionGlpiEnum.Pendiente;
    public int Intentos { get; set; }
    public string? UltimoError { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaProceso { get; set; }

    public Equipo Equipo { get; set; } = null!;
}
