using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>Catálogo de vehículos de la institución (pantalla Transporte de Transportación).</summary>
public interface IVehiculoService
{
    /// <summary>Página filtrada por búsqueda y estado, con los conteos por estado (filtrados por búsqueda, no por estado).</summary>
    Task<Result<VehiculosResponse>> ListarAsync(ConsultarVehiculosRequest request, CancellationToken ct = default);

    /// <summary>Vehículos activos por placa, para elegir uno en el plan del día.</summary>
    Task<Result<IReadOnlyList<VehiculoResponse>>> ListarActivosAsync(CancellationToken ct = default);

    Task<Result<int>> CrearAsync(GuardarVehiculoRequest request, CancellationToken ct = default);
    Task<Result> ActualizarAsync(GuardarVehiculoRequest request, CancellationToken ct = default);
    Task<Result> CambiarActivoAsync(int vehiculoId, bool activo, CancellationToken ct = default);
}
