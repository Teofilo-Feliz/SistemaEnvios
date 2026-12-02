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

    /// <summary>
    /// El lote del QR que muestra Trámite. Si venció se devuelve igual, marcado <c>Vencido</c> (y no
    /// se toma). Si no, el primer escaneo lo toma: desde ahí solo esa persona lo abre y lo confirma;
    /// a cualquier otra se le responde Conflict "Ya lo está recibiendo {nombre}.". Un perfil sin
    /// permiso, quien entregó, el dueño del traslado o quien vio el código no lo toman y su intento
    /// queda registrado.
    /// </summary>
    Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorTokenAsync(Guid token, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El lote del código corto (sin distinguir mayúsculas, sin espacios ni guiones). Escribir el
    /// código lo toma igual que escanear el QR.
    /// </summary>
    Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorCodigoAsync(string codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Quien no tiene recepciones.gestionar escaneó el QR (o escribió el código): si el lote existe,
    /// queda ESCANEO_NO_AUTORIZADO en cada uno de sus envíos; si no, no se registra nada. No lo
    /// toma. Devuelve siempre el Forbidden que se le responde (el mismo mensaje de perfil de siempre).
    /// </summary>
    Task<Result> RegistrarIntentoNoAutorizadoAsync(Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Recibe y verifica en un solo paso, todo o nada: por cada envío crea (o continúa) la
    /// recepción, registra cada equipo y la completa (RECIBIDO_TECNOLOGIA o _INCIDENCIA).
    /// </summary>
    Task<Result<RecibirDeTramiteResponse>> RecibirAsync(
        RecibirDeTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
