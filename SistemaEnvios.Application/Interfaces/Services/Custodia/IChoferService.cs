using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Lo que hace el chofer desde su flota, siempre sobre sus propias entregas. Quién es el chofer
/// lo decide el usuario autenticado contra ChoferInterno.UsuarioId, no el perfil.
/// </summary>
public interface IChoferService
{
    /// <summary>Lo vigente: lo que debe confirmar y lo que tiene a su cargo, sin importar la fecha.</summary>
    /// <remarks>
    /// El chofer ve su pantalla. Global (superadministrador) o Transportación ven la del chofer que indique
    /// <paramref name="choferInternoId"/>, en solo consulta: sin los QR ni los códigos, que son del
    /// chofer. Sin chofer elegido, Global recibe "no vinculado". Un chofer que pide otro, Forbidden.
    /// </remarks>
    Task<Result<MisEnviosResponse>> ListarMisEnviosAsync(int? choferInternoId = null, CancellationToken ct = default);

    /// <summary>
    /// Lo que terminó entre dos días incluidos (hora de República Dominicana): entregado,
    /// rechazado, reasignado o vencido. Sin fechas, los últimos DIAS_HISTORIAL_POR_DEFECTO días
    /// hasta hoy. Sin pedir otro, cada quien ve lo suyo (un chofer, aunque su perfil sea
    /// Transportación). Quien supervisa (Global o Transportación) ve lo de todos con
    /// <paramref name="todos"/> o, con <paramref name="choferInternoId"/>, lo de uno. Un chofer que
    /// pide otro recibe Forbidden.
    /// </summary>
    Task<Result<IReadOnlyList<EntregaCerradaChofer>>> ListarHistorialAsync(
        DateOnly? desde, DateOnly? hasta, int? choferInternoId = null, bool todos = false, CancellationToken ct = default);

    /// <summary>Los choferes para filtrar el historial. Solo Global.</summary>
    Task<Result<IReadOnlyList<ChoferDelHistorial>>> ListarChoferesDelHistorialAsync(CancellationToken ct = default);

    /// <summary>
    /// Abre la entrega. Con <paramref name="escaneado"/> (llegó leyendo el QR) registra el escaneo;
    /// abrirla desde "Mis envíos" no cuenta como escaneo. A otro usuario le responde NotFound.
    /// </summary>
    Task<Result<EntregaParaChoferResponse>> AbrirEntregaAsync(
        Guid token, DatosDispositivo dispositivo, bool escaneado = true, CancellationToken ct = default);

    /// <summary>
    /// Abre una salida (varios envíos entregados juntos): cada entrega de la salida, como si se
    /// hubiera abierto su propio QR. Con <paramref name="escaneado"/> registra el escaneo en cada
    /// entrega pendiente. Si la salida no es del chofer, responde NotFound.
    /// </summary>
    Task<Result<SalidaParaChoferResponse>> AbrirSalidaAsync(
        Guid tokenSalida, DatosDispositivo dispositivo, bool escaneado = true, CancellationToken ct = default);

    /// <summary>ENTREGADO_CHOFER → RECIBIDO_CHOFER → EN_TRANSITO. Exige marcar todos los equipos.</summary>
    Task<Result> ConfirmarEntregaAsync(Guid token, ConfirmarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El chofer llegó a la sede: los envíos hacia Tecnología pasan a
    /// PENDIENTE_RECEPCION_TRANSPORTACION con un token y un código corto por lote. Su tramo sigue
    /// abierto: responde hasta que Transportación confirme, y recién ahí se avisa a Trámite. Todo o nada.
    /// </summary>
    Task<Result<EntregaSedeResponse>> EntregarEnTransportacionAsync(EntregaLoteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El QR de la entrega en la sede venció y Transportación aún no confirma: genera token y código
    /// nuevos para lo que sigue pendiente de ese lote. Si no venció, devuelve los mismos. Si el lote
    /// no es del chofer, responde NotFound sin decir nada del envío.
    /// Si alguien de Transportación ya lo tomó: sin <paramref name="liberar"/> responde Conflict
    /// "Ya lo está recibiendo {nombre}." (un toque a destiempo no suelta la toma); con
    /// <paramref name="liberar"/> genera token y código nuevos aunque el anterior siga vigente,
    /// borra la toma y registra ESCANEO_LIBERADO.
    /// </summary>
    Task<Result<EntregaSedeResponse>> RenovarEntregaSedeAsync(Guid token, bool liberar, CancellationToken ct = default);

    /// <summary>
    /// En qué va el QR de la entrega en la sede que el chofer está mostrando (la pantalla lo consulta
    /// cada pocos segundos): Confirmado si Transportación ya recibió todo; si no, Escaneado si
    /// alguien lo tomó; si no, Vencido o Esperando. Se pide por envíos (el token se borra al
    /// confirmar). Solo envíos cuya última asignación es del chofer; si no, NotFound.
    /// </summary>
    /// <param name="token">
    /// El del código que muestra la pantalla. Si el lote ya tiene otro, <c>CodigoReemplazado</c>.
    /// </param>
    Task<Result<EstadoEntregaQrResponse>> EstadoEntregaSedeAsync(IReadOnlyList<int> envioIds, Guid? token = null, CancellationToken ct = default);

    /// <summary>
    /// El chofer dejó en una filial lo que lleva para ella (todo a la misma filial): pasa a
    /// PENDIENTE_RECEPCION_FILIAL con un token y un código corto para todo el lote, como en la sede.
    /// Sigue respondiendo hasta que la filial lo confirme con ese QR o código. Lo que ya marcó antes de
    /// esta versión (por confirmar sin código) entra solo para generarle el código. Todo o nada.
    /// Renovar y consultar el estado del código usan las mismas rutas que la sede.
    /// </summary>
    Task<Result<EntregaSedeResponse>> EntregarEnFilialAsync(EntregaLoteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Quien entregó declaró que el chofer se llevó el envío sin confirmar: el chofer deja constancia
    /// de que lo tiene. Una sola vez; repetirlo no hace nada.
    /// </summary>
    Task<Result> ReconocerRetiroDeclaradoAsync(int envioId, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El chofer avisa de un problema en el camino: EN_TRANSITO → INCIDENCIA_TRANSPORTACION y
    /// Transportación recibe el aviso. No elige otro chofer: eso lo decide Transportación.
    /// </summary>
    Task<Result> ReportarIncidenciaAsync(int envioId, ReportarIncidenciaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>Los equipos de un envío que el chofer tiene a su cargo (para reportar faltantes o daños).</summary>
    Task<Result<IReadOnlyList<EquipoParaVerificar>>> ListarEquiposDeMiEnvioAsync(int envioId, CancellationToken ct = default);

    /// <summary>El envío vuelve a quien lo entregó (estado de origen de la asignación).</summary>
    Task<Result> RechazarEntregaAsync(Guid token, RechazarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
