namespace SistemaEnvios.Application.DTOs.Notificaciones;

/// <param name="Pendiente">Falso cuando lo que avisaba ya se resolvió (solo el Global ve esas).</param>
public sealed record NotificacionResponse(long NotificacionId,int? EnvioId,string? NumeroEnvio,string Tipo,string Titulo,string Mensaje,string DestinatarioRol,DateTime FechaCreacion,bool Pendiente = true);
