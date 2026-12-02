namespace SistemaEnvios.Domain.Constants;

/// <summary>
/// Lo que pasa alrededor de una entrega sin cambiar de manos los equipos. Un escaneo no es un
/// estado: el estado dice quién tiene el envío, y escanear no lo cambia. Estos eventos se
/// guardan en EventosCustodia para monitoreo y auditoría.
/// </summary>
public static class TiposEventoCustodia
{
    public const string EntregaAChofer = "ENTREGA_A_CHOFER";
    public const string Escaneo = "ESCANEO";
    public const string EscaneoNoAutorizado = "ESCANEO_NO_AUTORIZADO";
    public const string Confirmacion = "CONFIRMACION";
    public const string ConfirmacionManual = "CONFIRMACION_MANUAL";
    public const string Rechazo = "RECHAZO";
    public const string RetiroDeclarado = "RETIRO_DECLARADO";
    public const string AlertaEscaneoSinConfirmar = "ALERTA_ESCANEO_SIN_CONFIRMAR";
    public const string QrVencido = "QR_VENCIDO";
    public const string EntregaEnDestino = "ENTREGA_EN_DESTINO";
    public const string AlertaRecepcionPendiente = "ALERTA_RECEPCION_PENDIENTE";
    public const string IncidenciaEnRuta = "INCIDENCIA_EN_RUTA";
    public const string Transbordo = "TRANSBORDO";
    /// <summary>Transportación anuló una entrega que el chofer no confirmó (escaneó y se fue, o el cambio ya no hace falta).</summary>
    public const string AnulacionEntrega = "ANULACION_ENTREGA";
    /// <summary>Transportación deshizo un "entregué en la filial" marcado por error.</summary>
    public const string EntregaDeshecha = "ENTREGA_DESHECHA";
    /// <summary>Transportación resolvió una incidencia en el camino: sigue el mismo chofer.</summary>
    public const string ContinuaEnRuta = "CONTINUA_EN_RUTA";

    // Trámite y Archivo: el tramo de Transportación a Tecnología.
    /// <summary>Trámite y Archivo recogió el envío en Transportación.</summary>
    public const string RecogidaTramite = "RECOGIDA_TRAMITE";
    /// <summary>Al recoger, Trámite no encontró algún equipo del envío.</summary>
    public const string FaltanteEnRecogida = "FALTANTE_EN_RECOGIDA";
    /// <summary>Trámite y Archivo entregó el envío en Tecnología.</summary>
    public const string EntregaTecnologiaTramite = "ENTREGA_TECNOLOGIA_TRAMITE";
    /// <summary>Tecnología recibió directo de Transportación, sin pasar por Trámite (respaldo, con motivo).</summary>
    public const string RecepcionSinTramite = "RECEPCION_SIN_TRAMITE";
    /// <summary>El envío lleva demasiado tiempo en Transportación sin que Trámite lo recoja.</summary>
    public const string AlertaSinRecoger = "ALERTA_SIN_RECOGER";
    /// <summary>Trámite recogió el envío y lleva demasiado tiempo sin entregarlo en Tecnología.</summary>
    public const string AlertaTrasladoDemorado = "ALERTA_TRASLADO_DEMORADO";

    // Confirmación de la entrega en la sede.
    /// <summary>Transportación verificó y confirmó lo que el chofer entregó en la sede.</summary>
    public const string RecepcionTransportacion = "RECEPCION_TRANSPORTACION";
    /// <summary>El chofer entregó en la sede y Transportación lleva demasiado tiempo sin confirmarlo.</summary>
    public const string AlertaSedeSinConfirmar = "ALERTA_SEDE_SIN_CONFIRMAR";

    // Confirmación de la entrega de Trámite y Archivo en Tecnología.
    /// <summary>Tecnología verificó y confirmó lo que Trámite y Archivo le entregó.</summary>
    public const string RecepcionTecnologiaTramite = "RECEPCION_TECNOLOGIA_TRAMITE";
    /// <summary>Trámite entregó en Tecnología y Tecnología lleva demasiado tiempo sin confirmarlo.</summary>
    public const string AlertaTecnologiaSinConfirmar = "ALERTA_TECNOLOGIA_SIN_CONFIRMAR";
    /// <summary>
    /// Alguien que no recogió ni entregó el lote (el superadministrador) mostró o generó su código.
    /// Queda a su nombre: quien vio el código no puede confirmar esa entrega como Tecnología.
    /// </summary>
    public const string CodigoRegenerado = "CODIGO_REGENERADO";

    // QR de un solo uso: el primer escaneo con permiso toma el lote (20261204_QrDeUnSoloUso.sql).
    // Un intento sin permiso no lo toma y queda como ESCANEO_NO_AUTORIZADO.
    /// <summary>Alguien de Transportación tomó el QR (o el código) del lote que el chofer entregó en la sede.</summary>
    public const string EscaneoSede = "ESCANEO_SEDE";
    /// <summary>Alguien de Tecnología tomó el QR (o el código) del lote que Trámite y Archivo le entregó.</summary>
    public const string EscaneoTecnologia = "ESCANEO_TECNOLOGIA";
    /// <summary>
    /// Se soltó un lote tomado sin confirmarlo: quien entrega generó otro código o el
    /// superadministrador lo liberó. El QR vuelve a servir para cualquiera con permiso.
    /// </summary>
    public const string EscaneoLiberado = "ESCANEO_LIBERADO";

    // Confirmación de la entrega del chofer en la filial (como la de la sede). El token, el código y
    // la toma viven en las mismas columnas de AsignacionesChofer que la sede: una asignación es de un
    // solo tramo, y la dirección del envío dice cuál es.
    /// <summary>Alguien de la filial de destino tomó el QR (o el código) del lote que el chofer le entregó.</summary>
    public const string EscaneoFilial = "ESCANEO_FILIAL";
    /// <summary>La filial verificó y confirmó lo que el chofer le entregó (con QR, código o, sin ellos, con motivo).</summary>
    public const string RecepcionFilial = "RECEPCION_FILIAL";

    /// <summary>Cada tipo en palabras, para el monitor, la línea de tiempo y el CSV.</summary>
    public static readonly IReadOnlyDictionary<string, string> Titulos = new Dictionary<string, string>
    {
        [EntregaAChofer] = "Entregado al chofer",
        [Escaneo] = "Escaneó el QR",
        [EscaneoNoAutorizado] = "Intento de escaneo no autorizado",
        [Confirmacion] = "Chofer confirmó los equipos",
        [ConfirmacionManual] = "Confirmación manual",
        [Rechazo] = "Chofer rechazó la entrega",
        [RetiroDeclarado] = "Retiro declarado",
        [AlertaEscaneoSinConfirmar] = "Alerta: escaneado sin confirmar",
        [QrVencido] = "QR vencido sin escanear",
        [EntregaEnDestino] = "Entregado en destino",
        [AlertaRecepcionPendiente] = "Alerta: recepción pendiente",
        [IncidenciaEnRuta] = "Problema en el camino",
        [Transbordo] = "Cambio de chofer",
        [AnulacionEntrega] = "Entrega anulada por Transportación",
        [EntregaDeshecha] = "Entrega en filial deshecha",
        [ContinuaEnRuta] = "Sigue con el mismo chofer",
        [RecogidaTramite] = "Recogido por Trámite y Archivo",
        [FaltanteEnRecogida] = "Faltante al recoger",
        [EntregaTecnologiaTramite] = "Entregado en Tecnología por Trámite",
        [RecepcionSinTramite] = "Recibido sin pasar por Trámite",
        [AlertaSinRecoger] = "Alerta: sin recoger en Transportación",
        [AlertaTrasladoDemorado] = "Alerta: traslado a Tecnología demorado",
        [RecepcionTransportacion] = "Recibido por Transportación",
        [AlertaSedeSinConfirmar] = "Alerta: entrega en la sede sin confirmar",
        [RecepcionTecnologiaTramite] = "Recibido por Tecnología de Trámite",
        [AlertaTecnologiaSinConfirmar] = "Alerta: entrega en Tecnología sin confirmar",
        [CodigoRegenerado] = "Código de entrega mostrado por el superadministrador",
        [EscaneoSede] = "Escaneado en la sede",
        [EscaneoTecnologia] = "Escaneado en Tecnología",
        [EscaneoLiberado] = "Código liberado",
        [EscaneoFilial] = "Escaneado en la filial",
        [RecepcionFilial] = "Recibido por la filial"
    };

    /// <summary>El título del tipo, o el código tal cual si es uno que no está en la lista.</summary>
    public static string Titulo(string tipo) => Titulos.TryGetValue(tipo, out var t) ? t : tipo;
}
