namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Los envíos que Trámite y Archivo entrega juntos en Tecnología (solo los que lleva encima).</summary>
public sealed class EntregarTramiteRequest
{
    public IReadOnlyList<int> EnvioIds { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}
