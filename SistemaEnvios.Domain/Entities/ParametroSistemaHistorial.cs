namespace SistemaEnvios.Domain.Entities;

/// <summary>Cada cambio de un parámetro: quién, cuándo, de qué valor a cuál.</summary>
public sealed class ParametroSistemaHistorial
{
    public long ParametroSistemaHistorialId { get; set; }
    public string Codigo { get; set; } = null!;
    public int ValorAnterior { get; set; }
    public int ValorNuevo { get; set; }
    public Guid UsuarioId { get; set; }
    public DateTime Fecha { get; set; }
}
