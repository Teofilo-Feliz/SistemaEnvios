namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un cambio hecho desde el módulo de Configuración: quién, cuándo, qué y de qué valor a cuál.
/// Los tiempos de alertas y el interruptor de GLPI guardan el suyo en ParametrosSistemaHistorial;
/// la pantalla de historial muestra los dos juntos.
/// </summary>
public sealed class CambioConfiguracion
{
    public long CambioConfiguracionId { get; set; }

    /// <summary>Ver <see cref="Constants.SeccionesConfiguracion"/>.</summary>
    public string Seccion { get; set; } = null!;

    /// <summary>Qué se cambió, legible: "Tipo de equipo «Laptop»".</summary>
    public string Elemento { get; set; } = null!;

    public string? ValorAnterior { get; set; }
    public string? ValorNuevo { get; set; }
    public Guid UsuarioId { get; set; }
    public DateTime Fecha { get; set; }
}
