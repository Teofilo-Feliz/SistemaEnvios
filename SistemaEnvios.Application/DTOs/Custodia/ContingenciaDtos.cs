namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Retiro declarado y confirmación manual: el motivo es obligatorio (1 a 2000 caracteres).</summary>
public sealed class MotivoRequest
{
    public string Motivo { get; init; } = "";
}

/// <summary>Una alerta de custodia que sigue sin resolverse.</summary>
/// <param name="Tipo">ESCANEO_SIN_CONFIRMAR o RECEPCION_PENDIENTE.</param>
/// <param name="Desde">Desde cuándo corre el tiempo: el primer escaneo, o la entrega en la filial.</param>
public sealed record AlertaCustodiaResponse(
    int EnvioId,
    string NumeroEnvio,
    string Tipo,
    string NombreChofer,
    DateTime Desde,
    string Mensaje);
