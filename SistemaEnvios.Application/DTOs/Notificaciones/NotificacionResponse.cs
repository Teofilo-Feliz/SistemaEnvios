namespace SistemaEnvios.Application.DTOs.Notificaciones;

/// <param name="Pendiente">Falso cuando lo que avisaba ya se resolvió (solo el Global ve esas).</param>
/// <param name="Leida">El usuario que consulta ya lo abrió (cada usuario tiene las suyas).</param>
public sealed record NotificacionResponse(long NotificacionId,int? EnvioId,string? NumeroEnvio,string Tipo,string Titulo,string Mensaje,string DestinatarioRol,DateTime FechaCreacion,bool Pendiente = true,bool Leida = false);
