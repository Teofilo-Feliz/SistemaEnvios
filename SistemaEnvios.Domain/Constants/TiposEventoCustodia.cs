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
        [ContinuaEnRuta] = "Sigue con el mismo chofer"
    };

    /// <summary>El título del tipo, o el código tal cual si es uno que no está en la lista.</summary>
    public static string Titulo(string tipo) => Titulos.TryGetValue(tipo, out var t) ? t : tipo;
}
