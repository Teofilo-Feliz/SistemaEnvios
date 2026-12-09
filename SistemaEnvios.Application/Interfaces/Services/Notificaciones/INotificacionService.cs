using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Notificaciones;
namespace SistemaEnvios.Application.Interfaces.Services;
public interface INotificacionService
{
    Task<Result<PaginaResponse<NotificacionResponse>>> ListarAsync(ConsultarNotificacionesRequest request,CancellationToken ct=default);

    /// <summary>La campana del usuario: qué avisos le tocan lo decide su perfil, no el navegador.</summary>
    Task<Result<PaginaResponse<NotificacionResponse>>> ListarMiasAsync(ConsultarMisNotificacionesRequest request, CancellationToken ct = default);

    /// <summary>
    /// Cuántas de la campana del usuario siguen pendientes entre los tipos indicados. El mismo
    /// criterio que <see cref="ListarMiasAsync"/>, en una sola consulta en vez de una por tipo.
    /// </summary>
    Task<int> ContarMiasPendientesAsync(IReadOnlyCollection<string> tipos, CancellationToken ct = default);

    /// <summary>
    /// Marca de lo último que llegó al perfil del usuario, para el chequeo rápido de la campana.
    /// Una sola lectura de índice: se pide cada pocos segundos.
    /// </summary>
    Task<UltimaNotificacionResponse> UltimaMiaAsync(CancellationToken ct = default);

    /// <summary>
    /// El usuario abrió el aviso: deja de salir en su campana (no en la de los demás). Idempotente.
    /// NotFound si el aviso no es de su campana (el mismo filtro por perfil que <see cref="ListarMiasAsync"/>).
    /// </summary>
    Task<Result> MarcarLeidaAsync(long notificacionId, CancellationToken ct = default);

    /// <summary>
    /// "Marcar todas como leídas": los pendientes sin leer de la campana del usuario. Con
    /// <paramref name="hastaId"/> (el mayor id que mostraba su lista), solo hasta ese: lo que llegó
    /// después y aún no vio no se marca.
    /// </summary>
    Task<Result<MarcadasComoLeidasResponse>> MarcarTodasLeidasAsync(long? hastaId = null, CancellationToken ct = default);
}
