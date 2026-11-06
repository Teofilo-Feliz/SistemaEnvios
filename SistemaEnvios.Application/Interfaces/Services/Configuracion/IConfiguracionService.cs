using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El módulo de Configuración: lo que el perfil Global ajusta del sistema de envíos sin tocar
/// código. Nada de seguridad: quién es quién lo dice AuthManager. Toda escritura exige perfil
/// Global y deja historial.
/// </summary>
public interface IConfiguracionService
{
    /// <summary>Abierto a cualquier usuario autenticado (alimenta el aviso de GLPI apagada).</summary>
    Task<Result<EstadoGlpiResponse>> ObtenerGlpiAsync(CancellationToken ct = default);

    Task<Result> CambiarGlpiAsync(bool activa, CancellationToken ct = default);

    Task<Result<PaginaResponse<TicketSinValidarResponse>>> ListarTicketsSinValidarAsync(
        ParametrosPaginaSimple request, CancellationToken ct = default);

    /// <summary>
    /// Consulta GLPI. Si el ticket existe y no trae más de un equipo, la marca se quita y queda
    /// quién y cuándo. Si GLPI lo rechaza, la marca se mantiene con el motivo. Solo con la
    /// validación encendida.
    /// </summary>
    Task<Result<RevalidacionTicketResponse>> RevalidarTicketAsync(int envioEquipoId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<RevalidacionTicketResponse>>> RevalidarTodosAsync(CancellationToken ct = default);

    /// <summary>
    /// Cambia el número de un ticket sin validar, en cualquier estado del envío. El nuevo se
    /// comprueba en GLPI antes de guardarse; si GLPI lo acepta, la marca se quita.
    /// </summary>
    Task<Result<RevalidacionTicketResponse>> CorregirTicketAsync(int envioEquipoId, CorregirTicketRequest request, CancellationToken ct = default);

    Task<Result<EstadoTransportePrivadoResponse>> ObtenerTransportePrivadoAsync(CancellationToken ct = default);

    Task<Result> CambiarTransportePrivadoAsync(bool activo, CancellationToken ct = default);

    Task<Result<PaginaResponse<CambioConfiguracionResponse>>> ListarHistorialAsync(
        ConsultarHistorialConfiguracionRequest request, CancellationToken ct = default);
}
