namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>Usuario que entró con el rol de chofer y todavía no está vinculado a ningún chofer.</summary>
public sealed record UsuarioChoferDisponibleResponse(Guid UsuarioId, string NombreCompleto, string? Correo, DateTime FechaUltimaSincronizacion);
