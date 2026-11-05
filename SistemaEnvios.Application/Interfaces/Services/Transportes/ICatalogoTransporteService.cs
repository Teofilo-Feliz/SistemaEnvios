using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Transportes;
namespace SistemaEnvios.Application.Interfaces.Services;
public interface ICatalogoTransporteService
{
    Task<Result<PaginaResponse<TipoTransporteResponse>>> ListarTiposAsync(ConsultarCatalogoRequest request, CancellationToken ct = default);
    Task<Result<int>> CrearTipoAsync(GuardarTipoTransporteRequest request, CancellationToken ct = default);
    Task<Result> ActualizarTipoAsync(GuardarTipoTransporteRequest request, CancellationToken ct = default);
    Task<Result> CambiarTipoActivoAsync(int id, bool activo, CancellationToken ct = default);
    Task<Result<PaginaResponse<ChoferInternoResponse>>> ListarChoferesAsync(ConsultarCatalogoRequest request, CancellationToken ct = default);
    Task<Result<int>> CrearChoferAsync(GuardarChoferInternoRequest request, CancellationToken ct = default);
    Task<Result> ActualizarChoferAsync(GuardarChoferInternoRequest request, CancellationToken ct = default);
    Task<Result> CambiarChoferActivoAsync(int id, bool activo, CancellationToken ct = default);

    /// <summary>Usuarios que entraron con el rol de chofer y aún no están vinculados.</summary>
    Task<Result<IReadOnlyList<UsuarioChoferDisponibleResponse>>> ListarUsuariosChoferDisponiblesAsync(CancellationToken ct = default);

    /// <summary>Vincula (o con null desvincula) el usuario de AuthManager de un chofer.</summary>
    Task<Result> VincularUsuarioAsync(int choferInternoId, Guid? usuarioId, CancellationToken ct = default);
}
