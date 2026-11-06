namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Un tiempo configurable tal como lo ve el superadministrador.</summary>
/// <param name="ModificadoPor">Nombre de quien lo cambió por última vez; null si nunca se cambió.</param>
public sealed record ParametroSistemaResponse(
    string Codigo,
    int Valor,
    string Unidad,
    int Minimo,
    int Maximo,
    string Descripcion,
    DateTime? FechaModificacion,
    string? ModificadoPor);

public sealed class ActualizarParametroRequest
{
    public int Valor { get; init; }
}
