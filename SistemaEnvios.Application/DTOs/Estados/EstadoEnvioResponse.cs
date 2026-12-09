namespace SistemaEnvios.Application.DTOs.Estados;

public sealed record EstadoEnvioResponse(
    int EstadoEnvioId,
    string Codigo,
    string Nombre,
    string? Descripcion,
    bool EsFinal,
    bool Activo,
    // Solo marca un momento del historial: ningún envío se queda en él (EstadoEnvioCodigos.DePaso).
    bool DePaso = false,
    // Tiempo objetivo de la etapa en horas (sección Tiempos por etapa). Null = sin ese aviso.
    int? HorasAtencion = null,
    int? HorasAtrasado = null);
