namespace SistemaEnvios.Application.DTOs.Estados;

/// <summary>
/// El nombre vigente de un estado, para las etiquetas de cualquier pantalla
/// (GET /api/estados-envio/nombres). Lo lee todo usuario con sesión: no es un dato de nadie.
/// </summary>
/// <param name="HorasAtrasado">
/// Las horas para que la etapa se vea Atrasado (Configuración → Tiempos por etapa); null si la
/// etapa no se mide. La lista de envíos esconde "Solo atrasados" mientras ninguna lo tenga.
/// </param>
public sealed record NombreEstadoResponse(
    string Codigo,
    string Nombre,
    string? Descripcion,
    bool Activo,
    bool EsFinal,
    int? HorasAtrasado = null);
