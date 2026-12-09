namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un aviso que un usuario ya abrió: deja de salir en SU campana (no en la de los demás). En
/// "Ver todas" sigue, marcado como leído. No cambia lo que resuelve el aviso: uno resuelto sale de
/// la campana aunque nadie lo haya leído.
/// </summary>
public sealed class NotificacionLeida
{
    public Guid UsuarioId { get; set; }
    public long NotificacionId { get; set; }
    public DateTime FechaLectura { get; set; }
    public Notificacion? Notificacion { get; set; }
}
