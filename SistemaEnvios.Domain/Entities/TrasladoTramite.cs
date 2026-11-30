namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un traslado de Trámite y Archivo: quién recogió el envío en Transportación y cuándo lo entregó
/// en Tecnología. Hay uno por cada recogida.
/// </summary>
/// <remarks>
/// Se abre al recoger (RECIBIDO_TRAMITE_ARCHIVO) y se cierra al entregar en Tecnología
/// (<see cref="FechaEntrega"/>) o cuando Tecnología recibe directo. La base admite un solo traslado
/// activo por envío. Si un compañero entrega en nombre de quien recogió, queda su usuario en
/// <see cref="EntregadoPorUsuarioId"/> y el motivo en <see cref="MotivoEntregaEnNombre"/>.
/// </remarks>
public sealed class TrasladoTramite
{
    public int TrasladoTramiteId { get; set; }
    public int EnvioId { get; set; }

    /// <summary>Quien recogió en Transportación (usuario de AuthManager).</summary>
    public Guid UsuarioId { get; set; }

    /// <summary>Su nombre al momento de recoger.</summary>
    public string NombreUsuario { get; set; } = null!;

    public DateTime FechaRecogida { get; set; }
    public DateTime? FechaEntrega { get; set; }

    /// <summary>Solo cuando entregó otro de Trámite en nombre de quien recogió.</summary>
    public Guid? EntregadoPorUsuarioId { get; set; }

    public string? MotivoEntregaEnNombre { get; set; }

    public bool Activo { get; set; }

    public Envio Envio { get; set; } = null!;
}
