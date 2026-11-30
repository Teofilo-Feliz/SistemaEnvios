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

    /// <summary>
    /// El chofer marcó "Entregué en la sede": los equipos ya están en Transportación, pero hasta
    /// que Transportación los verifique y confirme con su propia sesión sigue respondiendo el
    /// chofer (su asignación sigue activa).
    /// </summary>
    public const string PendienteRecepcionTransportacion = "PENDIENTE_RECEPCION_TRANSPORTACION";
    public const string RecibidoPorTransportacion = "RECIBIDO_TRANSPORTACION";

    /// <summary>
    /// Trámite y Archivo verificó y recogió el envío en Transportación y lo lleva a Tecnología.
    /// Desde aquí responde quien lo recogió (su TrasladoTramite activo).
    /// </summary>
    public const string RecibidoPorTramiteArchivo = "RECIBIDO_TRAMITE_ARCHIVO";

    /// <summary>
    /// Trámite y Archivo entregó el envío en Tecnología; falta que Tecnología verifique los equipos.
    /// </summary>
    public const string EntregadoATecnologia = "ENTREGADO_TECNOLOGIA";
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
    /// Estados que solo marcan un momento en el historial: en la misma operación el envío pasa al
    /// siguiente, así que ningún envío se queda en ellos.
    /// </summary>
    /// <remarks>
    /// RECIBIDO_CHOFER → EN_TRANSITO (EntregasAChofer.AplicarConfirmacionAsync),
    /// DESPACHADO_TECNOLOGIA → EN_TRANSPORTACION y DESPACHADO_TRANSPORTE_PRIVADO → EN_TRANSITO
    /// (EstadoEnvioService). Filtrar por estado actual con uno de estos siempre daba vacío.
    /// </remarks>
    public static readonly string[] DePaso =
    [
        RecibidoPorChofer,
        DespachadoPorTecnologia,
        DespachadoTransportePrivado
    ];

    /// <summary>
    /// Estados en los que los equipos de un envío siguen físicamente en su origen: mientras se
    /// prepara. Desde que se entregan al chofer (ENTREGADO_CHOFER) ya no están, aunque él todavía
    /// no haya confirmado: los tiene en la mano.
    /// </summary>
    /// <remarks>
    /// La ubicación del equipo no basta para saberlo: se mueve al recibirlo en el destino, no al salir.
    /// Si el chofer rechaza la entrega, el envío vuelve a su estado de partida y los equipos vuelven
    /// a contar en el origen sin hacer nada más.
    /// Antes ENTREGADO_CHOFER contaba como "aún en el origen"; se cambió a pedido de las filiales:
    /// un equipo entregado al chofer está fuera de la filial.
    /// </remarks>
    public static readonly string[] EquiposAunEnOrigen =
    [
        EnFilial,
        EnPreparacionTecnologia
    ];

    /// <summary>
    /// Estados en los que los equipos están físicamente en la base de Transportación: una parada
    /// intermedia, no su destino. El resto de los estados activos fuera del origen y del destino
    /// es "en camino" (los tiene un chofer o el responsable privado).
    /// </summary>
    public static readonly string[] EquiposEnTransportacion =
    [
        EntregadoATransportacion,
        // El chofer ya los dejó en la sede; falta que Transportación confirme.
        PendienteRecepcionTransportacion,
        RecibidoPorTransportacion,
        EnTransportacion,
        DespachadoPorTecnologia
    ];

    /// <summary>
    /// Estados en los que los equipos ya llegaron físicamente al destino del envío, aunque todavía
    /// no se haya completado la recepción (que es lo que mueve la ubicación guardada). Un equipo
    /// está en su destino desde que llega, no desde que lo reciben.
    /// </summary>
    public static readonly string[] EquiposEnDestino =
    [
        PendienteRecepcionFilial,
        EnEsperaDeTecnologia,
        EnProcesoDeRevision
    ];

    /// <summary>
    /// Etapas en las que el envío está bajo custodia de Transportación, en cualquiera de las
    /// dos direcciones del flujo. Fuera de estas el envío es de la filial o de Tecnología.
    /// </summary>
    /// <remarks>
    /// ENTREGADO_CHOFER todavía es responsabilidad de quien entrega, pero Transportación lo ve
    /// para supervisar las entregas a sus choferes. PENDIENTE_RECEPCION_FILIAL sigue siendo del
    /// chofer hasta que la filial verifique. PENDIENTE_RECEPCION_TRANSPORTACION también es del
    /// chofer, pero quien la confirma es Transportación: tiene que verla.
    /// </remarks>
    public static readonly string[] EtapasTransportacion =
    [
        EntregadoATransportacion,
        EntregadoAChofer,
        RecibidoPorChofer,
        PendienteRecepcionFilial,
        EnTransito,
        PendienteRecepcionTransportacion,
        RecibidoPorTransportacion,
        IncidenciaEnTransportacion,
        DespachadoPorTecnologia,
        EnTransportacion
    ];

    /// <summary>
    /// Etapas del tramo de Trámite y Archivo, de Transportación a Tecnología: lo que espera que
    /// Trámite lo recoja, lo que Trámite lleva y lo que ya entregó y falta que Tecnología verifique.
    /// </summary>
    /// <remarks>
    /// A propósito no se agregan a <see cref="EtapasTransportacion"/> (Transportación deja de
    /// responder al entregar a Trámite) ni a <see cref="EquiposAunEnOrigen"/> (los equipos ya
    /// salieron de la filial). Tampoco PENDIENTE_RECEPCION_TRANSPORTACION: Trámite solo recoge lo
    /// que Transportación ya confirmó.
    /// </remarks>
    public static readonly string[] EtapasTramite =
    [
        RecibidoPorTransportacion,
        RecibidoPorTramiteArchivo,
        EntregadoATecnologia
    ];
}
