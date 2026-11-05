namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Algo que pasó alrededor de la custodia de un envío: un escaneo, una confirmación, una alerta.
/// Solo se agregan, nunca se editan: son la evidencia para monitoreo y auditoría. Los tipos están
/// en <see cref="Constants.TiposEventoCustodia"/>.
/// </summary>
public sealed class EventoCustodia
{
    public long EventoCustodiaId { get; set; }
    public int EnvioId { get; set; }
    public int? AsignacionChoferId { get; set; }
    public string Tipo { get; set; } = null!;

    /// <summary>Null cuando lo genera el propio sistema (alertas, vencimientos).</summary>
    public Guid? UsuarioId { get; set; }

    public int? ChoferInternoId { get; set; }

    /// <summary>Hora del servidor, nunca la del teléfono.</summary>
    public DateTime Fecha { get; set; }

    public string? Ip { get; set; }
    public string? Dispositivo { get; set; }

    /// <summary>Solo si el chofer dio permiso de ubicación en el navegador.</summary>
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }

    public string? Observaciones { get; set; }

    public Envio Envio { get; set; } = null!;
    public AsignacionChofer? Asignacion { get; set; }
    public ChoferInterno? ChoferInterno { get; set; }
}
