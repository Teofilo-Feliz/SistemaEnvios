namespace SistemaEnvios.Domain.Constants;

public static class EstadoEnvioCodigos
{
    public const string EnFilial = "EN_FILIAL";

    /// <summary>
    /// Flujo anterior: la filial entregaba a Transportación y el encargado confirmaba por el chofer.
    /// Lo reemplaza <see cref="EntregadoAChofer"/>; se conserva por el historial de envíos viejos.
    /// </summary>
    public const string EntregadoATransportacion = "ENTREGADO_TRANSPORTACION";

    /// <summary>
    /// Quien tiene el envío (la filial en la ida, Transportación en la vuelta, o el chofer A en un
    /// transbordo) se lo entregó al chofer y muestra el QR. La responsabilidad sigue siendo de quien
    /// entrega hasta que el chofer confirme.
    /// </summary>
    public const string EntregadoAChofer = "ENTREGADO_CHOFER";

    /// <summary>
    /// El chofer verificó y confirmó los equipos: desde aquí responde él. Pasa a EN_TRANSITO en la
    /// misma operación; queda en el historial como el momento exacto del cambio de manos.
    /// </summary>
    public const string RecibidoPorChofer = "RECIBIDO_CHOFER";
    public const string DespachadoTransportePrivado = "DESPACHADO_TRANSPORTE_PRIVADO";
    public const string EnProcesoConfirmacionTransportacion = "PENDIENTE_CONFIRMACION_TRANSPORTE";
    public const string ConfirmadoPorTransportacion = "CONFIRMADO_TRANSPORTACION";
    public const string EnTransito = "EN_TRANSITO";
    public const string RecibidoPorTransportacion = "RECIBIDO_TRANSPORTACION";
    public const string EnEsperaDeTecnologia = "ESPERA_TECNOLOGIA";
    public const string EnProcesoDeRevision = "EN_REVISION";
    public const string RecibidoPorTecnologia = "RECIBIDO_TECNOLOGIA";

    /// <summary>
    /// El envío llegó y se recibió, pero algún equipo venía mal. El envío termina igual; lo que
    /// sigue abierto es el caso, para la vuelta siguiente.
    /// </summary>
    public const string RecibidoPorTecnologiaConIncidencia = "RECIBIDO_TECNOLOGIA_INCIDENCIA";
    public const string IncidenciaEnTransportacion = "INCIDENCIA_TRANSPORTACION";

    public const string EnPreparacionTecnologia = "PREPARACION_TECNOLOGIA";
    public const string DespachadoPorTecnologia = "DESPACHADO_TECNOLOGIA";
    public const string EnTransportacion = "EN_TRANSPORTACION";
    public const string TransporteAsignado = "TRANSPORTE_ASIGNADO";
    public const string DespachadoPorTransportacion = "DESPACHADO_TRANSPORTACION";
    public const string PendienteRecepcionFilial = "PENDIENTE_RECEPCION_FILIAL";
    public const string RecibidoEnFilial = "RECIBIDO_FILIAL";
    public const string RecibidoEnFilialConIncidencia = "RECIBIDO_FILIAL_INCIDENCIA";
    public const string RecepcionValidadaEnFilial = "RECEPCION_VALIDADA_FILIAL";

    /// <summary>
    /// Estados en los que los equipos de un envío siguen físicamente en su origen: se prepara, o
    /// se entregó al chofer pero él todavía no confirmó. Desde que el chofer confirma, ya no están.
    /// </summary>
    /// <remarks>
    /// La ubicación del equipo no basta para saberlo: se mueve al recibirlo en el destino, no al salir.
    /// </remarks>
    public static readonly string[] EquiposAunEnOrigen =
    [
        EnFilial,
        EnPreparacionTecnologia,
        EntregadoAChofer
    ];

    /// <summary>
    /// Etapas en las que el envío está bajo custodia de Transportación, en cualquiera de las
    /// dos direcciones del flujo. Fuera de estas el envío es de la filial o de Tecnología.
    /// </summary>
    /// <remarks>
    /// ENTREGADO_CHOFER todavía es responsabilidad de quien entrega, pero Transportación lo ve
    /// para supervisar las entregas a sus choferes. PENDIENTE_RECEPCION_FILIAL sigue siendo del
    /// chofer hasta que la filial verifique.
    /// </remarks>
    public static readonly string[] EtapasTransportacion =
    [
        EntregadoATransportacion,
        EntregadoAChofer,
        RecibidoPorChofer,
        PendienteRecepcionFilial,
        EnTransito,
        RecibidoPorTransportacion,
        IncidenciaEnTransportacion,
        DespachadoPorTecnologia,
        EnTransportacion
    ];
}
