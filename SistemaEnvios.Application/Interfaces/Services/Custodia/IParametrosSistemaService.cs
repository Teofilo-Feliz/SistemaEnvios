using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>Los tiempos de alertas y vencimientos de la custodia, editables por el superadministrador.</summary>
public interface IParametrosSistemaService
{
    /// <summary>
    /// El valor vigente. Lanza <see cref="InvalidOperationException"/> si el código no existe: eso
    /// es un despliegue incompleto (falta el script de la base), no un error del usuario.
    /// </summary>
    Task<int> ObtenerValorAsync(string codigo, CancellationToken ct = default);

    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarAsync(CancellationToken ct = default);

    /// <summary>Cambia el valor dentro de [Minimo, Maximo] y deja historial (anterior, nuevo, quién, cuándo).</summary>
    Task<Result> ActualizarAsync(string codigo, ActualizarParametroRequest request, CancellationToken ct = default);
}
