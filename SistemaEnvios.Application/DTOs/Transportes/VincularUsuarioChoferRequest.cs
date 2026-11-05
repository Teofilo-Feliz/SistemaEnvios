namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>Null desvincula: el chofer deja de poder confirmar desde su flota.</summary>
public sealed class VincularUsuarioChoferRequest
{
    public Guid? UsuarioId { get; init; }
}
