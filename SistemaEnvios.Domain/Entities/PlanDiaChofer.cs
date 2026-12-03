namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// El plan de un chofer para un día de RD: con qué vehículo sale y qué filiales visita. Una sola
/// fila por (Fecha, ChoferInternoId); si cambia a mitad del día, se edita. Un vehículo está con un
/// solo chofer no terminado por día (UX_PlanesDiaChofer_VehiculoActivo).
/// </summary>
public sealed class PlanDiaChofer : AuditoriaEntitie
{
    public int PlanDiaChoferId { get; set; }

    /// <summary>Día de República Dominicana (<c>DiaRd</c>), nunca el día UTC.</summary>
    public DateOnly Fecha { get; set; }
    public int ChoferInternoId { get; set; }

    /// <summary>NULL: el chofer no sale ese día.</summary>
    public int? VehiculoId { get; set; }

    /// <summary>
    /// Transportación lo marcó al volver sin envíos a su cargo: libera el vehículo y el chofer deja
    /// de aparecerle a las filiales de su ruta.
    /// </summary>
    public bool TerminoRuta { get; set; }
    public DateTime? FechaTerminoRuta { get; set; }

    /// <summary>La fila se agregó como viaje de emergencia.</summary>
    public bool EsEmergencia { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public ChoferInterno ChoferInterno { get; set; } = null!;
    public Vehiculo? Vehiculo { get; set; }
    public ICollection<PlanDiaRuta> Ruta { get; set; } = [];
}
