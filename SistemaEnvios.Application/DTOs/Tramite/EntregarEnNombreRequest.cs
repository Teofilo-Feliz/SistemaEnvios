namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Entregar en Tecnología un envío que lleva encima otro compañero de Trámite y Archivo.</summary>
public sealed class EntregarEnNombreRequest
{
    public int EnvioId { get; init; }
    public string Motivo { get; init; } = string.Empty;
}
