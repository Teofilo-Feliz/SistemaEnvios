namespace SistemaEnvios.Domain.Enums;

/// <summary>Si el equipo sigue en el inventario. Se guarda en Equipos.EstadoInventario (tinyint).</summary>
public enum EstadoInventarioEquipoEnum : byte
{
    /// <summary>En el inventario: se puede asignar, enviar y recibir.</summary>
    Activo = 1,
    /// <summary>Fuera del inventario (dañado, obsoleto, robado...). No aparece en ninguna lista.</summary>
    DadoDeBaja = 2
}
