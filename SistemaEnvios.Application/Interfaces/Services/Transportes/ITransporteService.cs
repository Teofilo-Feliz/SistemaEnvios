using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Transportes;
namespace SistemaEnvios.Application.Interfaces.Services;

public interface ITransporteService
{
    Task<Result<int>> CrearAsync(CrearTransporteRequest request, CancellationToken cancellationToken = default);
    Task<Result<TransporteResponse>> ObtenerPorEnvioAsync(int envioId, CancellationToken cancellationToken = default);

    /// <summary>
    /// "Recepción del chofer": envíos entregados a un chofer que todavía no confirmó con el QR.
    /// Desde ahí Transportación puede confirmar en su nombre (confirmación manual).
    /// </summary>
    Task<Result<PaginaResponse<BandejaTransportacionResponse>>> ListarPendientesDeCustodiaAsync(ParametrosPaginaSimple request, CancellationToken cancellationToken = default);
    Task<Result> ActualizarAsync(ActualizarTransporteRequest request, CancellationToken cancellationToken = default);
}
