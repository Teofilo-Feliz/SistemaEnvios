namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un tipo de aviso de la campana (Notificacion.Tipo) tal como lo configura el Global en la sección
/// Notificaciones: si se crea, si suena y a qué áreas va (<see cref="Destinos"/>). Lo aplica
/// RepartoAvisosInterceptor al guardar cada aviso.
/// </summary>
public sealed class TipoAviso
{
    /// <summary>El mismo texto de Notificacion.Tipo (ENVIO_DISPONIBLE_TECNOLOGIA, CUSTODIA_QR_VENCIDO…).</summary>
    public string Codigo { get; set; } = null!;
    public string Nombre { get; set; } = null!;
    /// <summary>Para qué sirve, en palabras del usuario.</summary>
    public string Descripcion { get; set; } = null!;

    /// <summary>Apagado, el aviso no se crea para nadie (salvo que esté <see cref="Bloqueado"/>).</summary>
    public bool Activo { get; set; }

    /// <summary>Si hace sonar la campana. El interruptor general SONIDO_NOTIFICACIONES_ACTIVO manda sobre este.</summary>
    public bool Suena { get; set; }

    /// <summary>
    /// No se puede apagar ni quitarle el área que actúa (lleva al código de entrega o a asignar
    /// chofer). Sí se le pueden agregar áreas.
    /// </summary>
    public bool Bloqueado { get; set; }

    /// <summary>False en los avisos que no son de un envío (viaje de emergencia, GLPI): no hay "filial del envío".</summary>
    public bool AdmiteFilial { get; set; }

    public List<TipoAvisoDestino> Destinos { get; set; } = [];
}
