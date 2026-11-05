namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Evidencia técnica de quien actúa sobre una entrega: IP y navegador los pone el servidor; la
/// ubicación solo llega si el chofer dio permiso en su flota.
/// </summary>
public sealed record DatosDispositivo(string? Ip, string? Dispositivo, decimal? Latitud, decimal? Longitud);
