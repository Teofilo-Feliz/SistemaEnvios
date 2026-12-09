using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Notificaciones;

/// <summary>
/// Filtros de la campana y de la pantalla de notificaciones. Qué avisos entran lo decide el
/// perfil del usuario; estos filtros solo acotan dentro de eso.
/// </summary>
public sealed class ConsultarMisNotificacionesRequest : ParametrosPagina
{
    /// <summary>Tipo de aviso (ENVIO_DISPONIBLE_TECNOLOGIA, CUSTODIA_QR_VENCIDO, …). Vacío: todos.</summary>
    public string? Tipo { get; init; }

    /// <summary>Número de envío, o parte de él.</summary>
    public string? Buscar { get; init; }

    /// <summary>
    /// Incluir los avisos que ya se resolvieron. Solo lo atiende el perfil Global: los demás
    /// trabajan con lo que tienen pendiente.
    /// </summary>
    public bool IncluirResueltas { get; init; }

    /// <summary>
    /// Quitar los que el usuario ya abrió. La campana lo manda en true (su número es el total de
    /// esta consulta); "Ver todas" no, y ahí cada fila dice si está leída.
    /// </summary>
    public bool OcultarLeidas { get; init; }
}
