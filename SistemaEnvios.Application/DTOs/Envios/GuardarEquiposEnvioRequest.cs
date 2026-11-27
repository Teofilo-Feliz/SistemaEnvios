namespace SistemaEnvios.Application.DTOs.Envios;

/// <summary>
/// Los cambios de equipos de un envío en edición, de una vez: qué se quita, qué se agrega y qué
/// se corrige. Se guardan todos o ninguno.
/// </summary>
/// <remarks>
/// Antes la pantalla mandaba una petición por equipo, en fila, y cada equipo agregado consultaba
/// GLPI por separado: editar un envío de varios equipos tardaba la suma de todo, y si una petición
/// fallaba a la mitad el envío quedaba guardado a medias.
/// </remarks>
public sealed class GuardarEquiposEnvioRequest
{
    /// <summary>EnvioEquipoId de las asociaciones que salen del envío.</summary>
    public List<int> Quitar { get; init; } = [];

    public List<EquipoAAgregar> Agregar { get; init; } = [];

    public List<EquipoACorregir> Actualizar { get; init; } = [];
}

public sealed class EquipoAAgregar
{
    public int EquipoId { get; init; }
    public string NumeroTicket { get; init; } = null!;
    public string Observaciones { get; init; } = null!;
}

public sealed class EquipoACorregir
{
    public int EnvioEquipoId { get; init; }
    public string NumeroTicket { get; init; } = null!;
    public string Observaciones { get; init; } = null!;
}
