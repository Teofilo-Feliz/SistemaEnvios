using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Envios;
namespace SistemaEnvios.Application.Interfaces.Services;

public interface IEnvioEquipoService
{
    Task<Result<int>> AgregarAsync(AgregarEquipoEnvioRequest request, CancellationToken cancellationToken = default);
    Task<Result<PaginaResponse<EnvioEquipoResponse>>> ListarPorEnvioAsync(int envioId, ParametrosPaginaSimple request, CancellationToken cancellationToken = default);
    Task<Result<bool>> TicketDisponibleAsync(string numeroTicket, int? excluirEnvioEquipoId = null, CancellationToken cancellationToken = default);
    Task<Result> ActualizarAsync(ActualizarEnvioEquipoRequest request, CancellationToken cancellationToken = default);
    Task<Result> QuitarAsync(int envioEquipoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Quita, agrega y corrige equipos de un envío en una sola operación: mismas reglas que
    /// AgregarAsync, ActualizarAsync y QuitarAsync, GLPI consultado a la vez para todos los tickets,
    /// y todo o nada.
    /// </summary>
    Task<Result> GuardarEquiposAsync(int envioId, GuardarEquiposEnvioRequest request, CancellationToken cancellationToken = default);
}
