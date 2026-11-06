using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El catálogo de tipos de incidencia. Leer está abierto (las pantallas que registran incidencias
/// lo usan); crear, renombrar y activar/desactivar es solo del perfil Global.
/// </summary>
public interface ITipoIncidenciaService
{
    Task<Result<IReadOnlyList<TipoIncidenciaResponse>>> ListarAsync(ConsultarTiposIncidenciaRequest request, CancellationToken ct = default);

    Task<Result<string>> CrearAsync(CrearTipoIncidenciaRequest request, CancellationToken ct = default);

    Task<Result> RenombrarAsync(string codigo, ActualizarTipoIncidenciaRequest request, CancellationToken ct = default);

    Task<Result> CambiarActivoAsync(string codigo, bool activo, CancellationToken ct = default);
}
