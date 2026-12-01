using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Soporte técnico confirma con su propia sesión lo que Trámite y Archivo dice haber dejado en
/// Tecnología. Solo los perfiles Tecnología y Global.
/// </summary>
public interface IRecepcionTramiteService
{
    /// <summary>Los lotes por confirmar y lo que Trámite trajo sin marcar la entrega.</summary>
    Task<Result<PendientesTramiteRecepcionResponse>> ObtenerPendientesAsync(CancellationToken ct = default);

    /// <summary>El lote del QR que muestra Trámite. Si venció se devuelve igual, marcado <c>Vencido</c>.</summary>
    Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorTokenAsync(Guid token, CancellationToken ct = default);

    /// <summary>El lote del código corto (sin distinguir mayúsculas, sin espacios ni guiones).</summary>
    Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorCodigoAsync(string codigo, CancellationToken ct = default);

    /// <summary>
    /// Recibe y verifica en un solo paso, todo o nada: por cada envío crea (o continúa) la
    /// recepción, registra cada equipo y la completa (RECIBIDO_TECNOLOGIA o _INCIDENCIA).
    /// </summary>
    Task<Result<RecibirDeTramiteResponse>> RecibirAsync(
        RecibirDeTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
