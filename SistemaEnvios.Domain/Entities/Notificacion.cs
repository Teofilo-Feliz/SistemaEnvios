namespace SistemaEnvios.Domain.Entities;
public sealed class Notificacion
{
    public long NotificacionId { get; set; }
    /// <summary>Null en los avisos que no son de un envío (p. ej. "GLPI responde de nuevo").</summary>
    public int? EnvioId { get; set; }
    public string Tipo { get; set; } = null!;
    public string Titulo { get; set; } = null!;
    public string Mensaje { get; set; } = null!;
    public string DestinatarioRol { get; set; } = null!;
    public Guid? DestinatarioUsuarioId { get; set; }
    public DateTime FechaCreacion { get; set; }

    /// <summary>El viaje de emergencia que avisa (solo el aviso TRANSPORTACION_VIAJE_EMERGENCIA).</summary>
    public int? SolicitudViajeEmergenciaId { get; set; }
    public Envio? Envio { get; set; }
    public SolicitudViajeEmergencia? SolicitudViajeEmergencia { get; set; }
}
