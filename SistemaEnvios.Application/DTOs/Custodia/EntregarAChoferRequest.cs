namespace SistemaEnvios.Application.DTOs.Custodia;

public sealed class EntregarAChoferRequest
{
    /// <summary>Nota de quien entrega (p. ej. "caja sellada"). Opcional.</summary>
    public string? Observaciones { get; init; }
}
