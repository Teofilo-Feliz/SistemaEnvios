using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Solo lectura: qué pasó con la custodia de los envíos que le tocan al usuario. El chofer no
/// tiene acceso; los demás perfiles ven lo de su alcance.
/// </summary>
public interface IMonitorCustodiaService
{
    Task<Result<PaginaResponse<EventoCustodiaResponse>>> ConsultarEventosAsync(ConsultarEventosCustodiaRequest request, CancellationToken ct = default);

    Task<Result<IndicadoresCustodiaResponse>> ObtenerIndicadoresAsync(CancellationToken ct = default);

    /// <summary>CSV con BOM UTF-8, las mismas columnas y filtros que la tabla.</summary>
    Task<Result<ArchivoCsv>> ExportarAsync(ConsultarEventosCustodiaRequest request, CancellationToken ct = default);

    /// <summary>Estados y eventos del envío, en orden; a igual fecha, primero el estado.</summary>
    Task<Result<IReadOnlyList<LineaDeTiempoItem>>> ObtenerLineaDeTiempoAsync(int envioId, CancellationToken ct = default);
}
