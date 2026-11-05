namespace SistemaEnvios.Application.DTOs.Transportes;

/// <param name="UsuarioId">Usuario de AuthManager vinculado; null si el chofer aún no puede usar su flota.</param>
/// <param name="NombreUsuario">Nombre con el que ese usuario entró al sistema.</param>
public sealed record ChoferInternoResponse(
    int ChoferInternoId, string NombreCompleto, string NumeroEmpleado, bool Activo,
    Guid? UsuarioId = null, string? NombreUsuario = null);
