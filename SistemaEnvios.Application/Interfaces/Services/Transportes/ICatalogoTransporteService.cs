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

    /// <summary>Choferes con el estado de su vínculo y los conteos por estado (filtrados por búsqueda, no por estado).</summary>
    Task<Result<GestionChoferesResponse>> ListarGestionChoferesAsync(ConsultarGestionChoferesRequest request, CancellationToken ct = default);
    /// <summary>Crea el chofer y lo vincula si la persona ya entró con ese código de empleado.</summary>
    Task<Result<ResultadoVinculoChoferResponse>> CrearChoferAsync(GuardarChoferInternoRequest request, CancellationToken ct = default);

    /// <summary>Guarda el chofer y re-evalúa siempre su vínculo por código de empleado.</summary>
    Task<Result<ResultadoVinculoChoferResponse>> ActualizarChoferAsync(GuardarChoferInternoRequest request, CancellationToken ct = default);

    /// <summary>Al habilitarlo, lo vincula si la persona ya entró con su código.</summary>
    Task<Result> CambiarChoferActivoAsync(int id, bool activo, CancellationToken ct = default);
}
