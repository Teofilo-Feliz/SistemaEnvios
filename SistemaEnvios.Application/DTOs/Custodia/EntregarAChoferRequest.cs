namespace SistemaEnvios.Application.DTOs.Custodia;

public sealed class EntregarAChoferRequest
{
    /// <summary>Nota de quien entrega (p. ej. "caja sellada"). Opcional.</summary>
    public string? Observaciones { get; init; }

    /// <summary>
    /// El chofer que se lo lleva, si el envío todavía no tiene transporte (espera chofer): se
    /// registra el transporte institucional con él y se entrega. Con transporte, si viene, debe
    /// ser el mismo chofer; para otro se usa Cambiar chofer.
    /// </summary>
    public int? ChoferInternoId { get; init; }
}
