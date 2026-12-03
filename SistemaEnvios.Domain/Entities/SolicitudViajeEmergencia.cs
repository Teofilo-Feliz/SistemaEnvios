namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Una filial sin chofer en su ruta de hoy pide un viaje de emergencia. Una sola abierta por filial
/// y día de RD (UX_SolicitudesViajeEmergencia_Abierta). Se atiende sola cuando Transportación
/// agrega esa filial al plan de hoy de un chofer.
/// </summary>
public sealed class SolicitudViajeEmergencia
{
    public int SolicitudViajeEmergenciaId { get; set; }

    /// <summary>Día de República Dominicana (<c>DiaRd</c>), nunca el día UTC.</summary>
    public DateOnly Fecha { get; set; }
    public int UbicacionId { get; set; }

    /// <summary>Recortado, entre MIN_CARACTERES_MOTIVO y 200.</summary>
    public string Motivo { get; set; } = null!;
    public Guid SolicitadoPorUsuarioId { get; set; }
    public DateTime FechaSolicitud { get; set; }
    public bool Atendida { get; set; }
    public DateTime? FechaAtencion { get; set; }

    public Ubicacion Ubicacion { get; set; } = null!;
}
