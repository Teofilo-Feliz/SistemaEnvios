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
    /// <param name="usuarioFiltro">Solo Global: lo que lleva encima y los lotes de ese usuario de Trámite.</param>
    Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(Guid? usuarioFiltro = null, CancellationToken ct = default);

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
    /// <param name="liberar">
    /// Solo desde "Generar otro código" con el lote tomado por Tecnología: genera uno nuevo aunque
    /// el anterior siga vigente, borra la toma y registra ESCANEO_LIBERADO. Sin él, con el lote
    /// tomado, responde Conflict "Ya lo está recibiendo {nombre}." (no da el código).
    /// </param>
    Task<Result<EntregaTramiteResponse>> RenovarEntregaAsync(Guid token, bool liberar, CancellationToken ct = default);

    /// <summary>
    /// Lo mismo, por envío: para los entregados antes de que existiera el QR, que no tienen token,
    /// lo genera en ese momento. También para el superadministrador, que ve los lotes ajenos sin
    /// token. Con el lote tomado, las mismas reglas que por token: sin <paramref name="liberar"/>,
    /// Conflict; con él, código nuevo, toma borrada y ESCANEO_LIBERADO.
    /// </summary>
    Task<Result<EntregaTramiteResponse>> RenovarEntregaPorEnvioAsync(int envioId, bool liberar = false, CancellationToken ct = default);

    /// <summary>
    /// En qué va el QR que Trámite muestra en Tecnología (la pantalla lo consulta cada pocos
    /// segundos): Esperando, Escaneado (quién y cuándo), Confirmado (quién y cuándo) o Vencido. Por
    /// los envíos del lote, porque el token se borra al confirmar. Solo quien recogió o entregó
    /// (el último traslado de cada envío) o Global; a los demás, NotFound.
    /// </summary>
    /// <param name="token">
    /// El del código que muestra la pantalla. Si el lote ya tiene otro, <c>CodigoReemplazado</c>.
    /// </param>
    Task<Result<EstadoEntregaQrResponse>> EstadoEntregaAsync(IReadOnlyList<int> envioIds, Guid? token = null, CancellationToken ct = default);

    /// <summary>
    /// Recogidas y entregas del usuario entre dos días incluidos (hora de República Dominicana),
    /// agrupadas por día. Sin fechas: los últimos DIAS_HISTORIAL_POR_DEFECTO días hasta hoy.
    /// Trámite ve lo suyo; Global, lo de todos o, con <paramref name="usuarioId"/>, lo de uno.
    /// Trámite que pide a otro usuario recibe Forbidden.
    /// </summary>
    Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(
        DateOnly? desde, DateOnly? hasta, Guid? usuarioId = null, CancellationToken ct = default);

    /// <summary>Quienes tienen traslados, para filtrar el historial. Solo Global.</summary>
    Task<Result<IReadOnlyList<UsuarioDelHistorialTramite>>> ListarUsuariosDelHistorialAsync(CancellationToken ct = default);
}
