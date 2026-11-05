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
}
