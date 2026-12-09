namespace SistemaEnvios.Application.DTOs.Estados;

/// <param name="Devolucion">
/// Si este paso es el regreso del envío a quien lo entregó porque la entrega al chofer no se
/// completó: <see cref="TiposDevolucion.Rechazo"/> o <see cref="TiposDevolucion.Vencimiento"/>.
/// Null en cualquier otro paso. Distingue el "En filial" de un rechazo del de la creación.
/// </param>
public sealed record HistorialEstadoEnvioResponse(
    int HistorialEstadoEnvioId,
    int EnvioId,
    int EstadoEnvioId,
    // El nombre que el estado tenía cuando ocurrió el paso, no el de hoy: renombrar no reescribe el historial.
    string NombreEstado,
    DateTime Fecha,
    int UbicacionId,
    Guid UsuarioId,
    string? Observaciones,
    string? Devolucion = null);

/// <summary>Por qué un envío volvió a quien lo entregó al chofer.</summary>
public static class TiposDevolucion
{
    /// <summary>El chofer no lo recibió.</summary>
    public const string Rechazo = "RECHAZO";

    /// <summary>Nadie escaneó el QR a tiempo (lo hace el sistema).</summary>
    public const string Vencimiento = "VENCIMIENTO";
}
