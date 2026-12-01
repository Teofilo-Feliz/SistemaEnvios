namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Pantalla principal de Trámite y Archivo.</summary>
/// <param name="PorRecoger">Envíos hacia Tecnología esperando en Transportación.</param>
/// <param name="LlevoEncima">Lo que el usuario recogió y aún no entrega.</param>
/// <param name="DeCompaneros">Lo que llevan encima otros usuarios de Trámite y Archivo.</param>
public sealed record PendientesTramiteResponse(
    IReadOnlyList<EnvioTramiteResponse> PorRecoger,
    IReadOnlyList<EnvioTramiteResponse> LlevoEncima,
    IReadOnlyList<EnvioTramiteResponse> DeCompaneros);

/// <param name="Desde">Desde cuándo está en la situación actual (en Transportación o recogido).</param>
/// <param name="EquiposFaltantes">
/// Equipos ya reportados como faltantes (no están en <paramref name="Equipos"/>). El envío sigue
/// igual, aunque falten todos: lo cierra Tecnología con incidencia.
/// </param>
/// <param name="LlevaNombre">Quién lo lleva encima (solo en "de compañeros").</param>
public sealed record EnvioTramiteResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    DateTime Desde,
    int EquiposFaltantes,
    string? LlevaNombre,
    IReadOnlyList<EquipoTramiteResponse> Equipos);

/// <param name="ConIncidencia">True si el equipo ya tiene una incidencia registrada.</param>
public sealed record EquipoTramiteResponse(
    int EnvioEquipoId,
    string TipoEquipo,
    string? Serial,
    string? Etiqueta,
    bool ConIncidencia);
