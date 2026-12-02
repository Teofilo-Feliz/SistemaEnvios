namespace SistemaEnvios.Application.DTOs.Notificaciones;

/// <summary>
/// El chequeo rápido de la campana: una marca de "lo último que llegó" para el perfil del usuario.
/// El navegador no la interpreta, solo la compara con la anterior: si cambió, pide la campana
/// completa. Null si el perfil no recibe avisos o todavía no tiene ninguno.
/// </summary>
public sealed record UltimaNotificacionResponse(string? Marca);
