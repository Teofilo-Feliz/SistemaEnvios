using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Lo que hace Trámite y Archivo: recoger en Transportación los envíos que van hacia Tecnología y
/// entregarlos en Tecnología. Quién lleva cada envío lo dice el TrasladoTramite del usuario autenticado.
/// </summary>
public interface ITramiteService
{
    /// <summary>Lo que hay por recoger, lo que el usuario lleva encima y lo que llevan sus compañeros.</summary>
    Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(CancellationToken ct = default);

    /// <summary>
    /// RECIBIDO_TRANSPORTACION → RECIBIDO_TRAMITE_ARCHIVO verificando cada equipo. Todo o nada; un
    /// envío donde faltan todos los equipos deja sus incidencias pero se queda en Transportación.
    /// </summary>
    Task<Result<RecogerResponse>> RecogerAsync(RecogerRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Entrega en Tecnología lo que el usuario lleva encima (ENTREGADO_TECNOLOGIA, por confirmar).
    /// Todo o nada. Devuelve un token (QR) y un código corto para todo el lote.
    /// </summary>
    Task<Result<EntregaTramiteResponse>> EntregarAsync(EntregarTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Entrega en Tecnología un envío que lleva otro usuario de Trámite y Archivo, con motivo. Su
    /// propio token y código, como un lote de uno.
    /// </summary>
    Task<Result<EntregaTramiteResponse>> EntregarEnNombreAsync(EntregarEnNombreRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Vuelve a mostrar el QR y el código de un lote que espera la confirmación de Tecnología: el
    /// mismo si sigue vigente, otros (para todo el lote) si venció. Solo quien recogió o entregó, o
    /// Global (superadministrador), que puede refrescar el de cualquiera.
    /// </summary>
    Task<Result<EntregaTramiteResponse>> RenovarEntregaAsync(Guid token, CancellationToken ct = default);

    /// <summary>
    /// Lo mismo, por envío: para los entregados antes de que existiera el QR, que no tienen token,
    /// lo genera en ese momento.
    /// </summary>
    Task<Result<EntregaTramiteResponse>> RenovarEntregaPorEnvioAsync(int envioId, CancellationToken ct = default);

    /// <summary>
    /// Recogidas y entregas del usuario entre dos días incluidos (hora de República Dominicana),
    /// agrupadas por día. Sin fechas: los últimos 7 días hasta hoy.
    /// </summary>
    Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);
}
