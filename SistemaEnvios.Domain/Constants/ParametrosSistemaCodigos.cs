namespace SistemaEnvios.Domain.Constants;

/// <summary>Códigos de ParametrosSistema. Los valores los edita el superadministrador.</summary>
public static class ParametrosSistemaCodigos
{
    /// <summary>Minutos desde el primer escaneo sin confirmar para alertar.</summary>
    public const string MinAlertaEscaneo = "MIN_ALERTA_ESCANEO";

    /// <summary>
    /// Minutos para que venza el QR de entrega al chofer si nadie lo escanea. Al vencer, el envío
    /// vuelve a quien lo entregó. Sección Códigos QR de Configuración.
    /// </summary>
    public const string MinVencimientoQrChofer = "MIN_VENCIMIENTO_QR_CHOFER";

    /// <summary>
    /// Minutos que sirven el QR y el código corto que el chofer muestra en la sede para que
    /// Transportación confirme. Vencidos, el chofer los renueva. Sección Códigos QR.
    /// </summary>
    public const string MinVencimientoCodigoSede = "MIN_VENCIMIENTO_CODIGO_SEDE";

    /// <summary>
    /// Minutos que sirven el QR y el código corto que Trámite y Archivo muestra en Tecnología para
    /// que soporte confirme. Vencidos, Trámite los renueva. Sección Códigos QR.
    /// </summary>
    public const string MinVencimientoCodigoTecnologia = "MIN_VENCIMIENTO_CODIGO_TECNOLOGIA";

    /// <summary>
    /// Minutos que sirven el QR y el código corto que el chofer muestra en la filial para que la
    /// filial confirme lo que le entregó. Vencidos, el chofer los renueva o la filial recibe con
    /// motivo. Sección Códigos QR.
    /// </summary>
    public const string MinVencimientoCodigoFilial = "MIN_VENCIMIENTO_CODIGO_FILIAL";

    /// <summary>Horas desde que el chofer entregó en la filial sin que la filial reciba.</summary>
    public const string HorasAlertaRecepcionFilial = "HORAS_ALERTA_RECEPCION_FILIAL";

    /// <summary>Horas desde que el envío llegó a Transportación sin que Trámite y Archivo lo recoja.</summary>
    public const string HorasAlertaRecogidaTramite = "HORAS_ALERTA_RECOGIDA_TRAMITE";

    /// <summary>Horas desde que Trámite y Archivo recogió el envío sin entregarlo en Tecnología.</summary>
    public const string HorasAlertaTrasladoTramite = "HORAS_ALERTA_TRASLADO_TRAMITE";

    /// <summary>Minutos desde que el chofer entregó en la sede sin que Transportación lo confirme, para alertar.</summary>
    public const string MinAlertaConfirmacionSede = "MIN_ALERTA_CONFIRMACION_SEDE";

    /// <summary>Minutos desde que Trámite y Archivo entregó en Tecnología sin que Tecnología lo confirme, para alertar.</summary>
    public const string MinAlertaConfirmacionTecnologia = "MIN_ALERTA_CONFIRMACION_TECNOLOGIA";

    /// <summary>Cada cuántos minutos se revisan alertas y vencimientos.</summary>
    public const string MinIntervaloRevisionAlertas = "MIN_INTERVALO_REVISION_ALERTAS";

    /// <summary>
    /// Interruptor (1 encendida, 0 apagada) de la validación de tickets con GLPI. Apagada, los
    /// equipos entran sin consultar GLPI y quedan marcados como "ticket sin validar". No es un
    /// tiempo: no se lista entre las alertas; se cambia desde la sección GLPI de Configuración.
    /// </summary>
    public const string GlpiValidacionActiva = "GLPI_VALIDACION_ACTIVA";

    /// <summary>
    /// Cada cuántos minutos el proceso automático valida en GLPI los tickets que entraron sin
    /// validar (y, con la validación apagada, pregunta si GLPI ya responde). Se edita en la sección
    /// GLPI de Configuración, no entre las alertas.
    /// </summary>
    public const string MinIntervaloRevalidacionGlpi = "MIN_INTERVALO_REVALIDACION_GLPI";

    /// <summary>
    /// Segundos que se espera a GLPI en cada consulta (sesión, intentos y reintento incluidos)
    /// antes de darlo por caído. Siempre por debajo de los 20 s que espera el navegador.
    /// </summary>
    public const string SegEsperaGlpi = "SEG_ESPERA_GLPI";

    /// <summary>Tras varios fallos seguidos, segundos que se deja de consultar GLPI y se responde al instante.</summary>
    public const string SegPausaGlpi = "SEG_PAUSA_GLPI";

    /// <summary>
    /// Días que se espera para volver a consultar en GLPI un ticket que GLPI rechazó, por si lo
    /// corrigieron en la mesa de ayuda. Sección GLPI de Configuración.
    /// </summary>
    public const string DiasRevalidacionRechazoGlpi = "DIAS_REVALIDACION_RECHAZO_GLPI";

    /// <summary>
    /// Horas que el aviso a Trámite y Archivo de "equipos con problema al recibir en Tecnología"
    /// sigue pendiente en su campana. El envío ya quedó recibido y nada lo cierra: se cierra por
    /// tiempo. Sección Alertas.
    /// </summary>
    public const string HorasAvisoProblemaTecnologia = "HORAS_AVISO_PROBLEMA_TECNOLOGIA";

    /// <summary>Envíos que Transportación puede entregar a un chofer en una misma salida (un solo QR). Sección Límites de operación.</summary>
    public const string MaxEnviosPorSalida = "MAX_ENVIOS_POR_SALIDA";

    /// <summary>Equipos que Tecnología puede asignar a una filial de una sola vez. Sección Límites de operación.</summary>
    public const string MaxEquiposPorAsignacion = "MAX_EQUIPOS_POR_ASIGNACION";

    /// <summary>
    /// Largo mínimo (contado sin los espacios del principio y del final) de los motivos y
    /// comentarios obligatorios. El máximo (500) no se configura: es el tamaño de la columna.
    /// Sección Límites de operación.
    /// </summary>
    public const string MinCaracteresMotivo = "MIN_CARACTERES_MOTIVO";

    /// <summary>
    /// Días que muestran los historiales (Monitor de custodia, Trámite y Archivo) al abrirlos sin
    /// fechas. El rango más grande que se puede pedir (92 días) no se configura: protege la base.
    /// Sección Límites de operación.
    /// </summary>
    public const string DiasHistorialPorDefecto = "DIAS_HISTORIAL_POR_DEFECTO";

    /// <summary>
    /// Interruptor general (1 encendido, 0 apagado) del sonido de las notificaciones nuevas.
    /// Apagado, no suena para nadie aunque el usuario lo tenga encendido en sus preferencias.
    /// Sección Notificaciones.
    /// </summary>
    public const string SonidoNotificacionesActivo = "SONIDO_NOTIFICACIONES_ACTIVO";

    /// <summary>
    /// Interruptor (1 encendido, 0 apagado) del plan del día obligatorio. Encendido, la filial solo
    /// ve a los choferes que tienen su filial en la ruta de hoy (día de RD). Apagado, todo funciona
    /// como antes. Sección Plan del día.
    /// </summary>
    public const string PlanDiarioRequerido = "PLAN_DIARIO_REQUERIDO";

    /// <summary>
    /// Los días de la semana que cuentan para las alertas en horas, como máscara: bit 0 = lunes …
    /// bit 6 = domingo (lunes a sábado = 63). Un día laborable cuenta completo. Sección Días
    /// laborables.
    /// </summary>
    public const string DiasLaborables = "DIAS_LABORABLES";

    /// <summary>
    /// Interruptor (1 encendido, 0 apagado) de "Las alertas cuentan solo tiempo laboral": las
    /// alertas en horas dejan de contar los días no laborables y los feriados. Las de minutos
    /// siguen con reloj. Sección Días laborables.
    /// </summary>
    public const string AlertasSoloTiempoLaboral = "ALERTAS_SOLO_TIEMPO_LABORAL";

    /// <summary>
    /// Cada cuántos segundos se actualizan solas las pantallas abiertas: cinco pantallas, la campana
    /// de la barra superior y el contador de avisos de Trámite y Archivo (un solo valor). No incluye
    /// el chequeo liviano de la campana, las tres esperas de 5 s de un QR (entrega al chofer, salida
    /// y QR de la sede), el aviso de GLPI apagada (2 min) ni el reloj del QR de la sede. Sección
    /// Notificaciones.
    /// </summary>
    public const string SegActualizacionPantallas = "SEG_ACTUALIZACION_PANTALLAS";

    /// <summary>Los parámetros que pertenecen a la sección GLPI y no a las alertas de custodia.</summary>
    public static readonly string[] DeGlpi =
        [GlpiValidacionActiva, MinIntervaloRevalidacionGlpi, SegEsperaGlpi, SegPausaGlpi, DiasRevalidacionRechazoGlpi];

    /// <summary>
    /// Los tiempos de la sección Alertas de Configuración. Es una lista cerrada y no "todo lo que no
    /// es de otra sección": así un parámetro retirado que quede en la base (inerte, a la espera de
    /// borrarlo) no reaparece en pantalla ni se puede editar.
    /// </summary>
    public static readonly string[] DeAlertas =
    [
        MinAlertaEscaneo, HorasAlertaRecepcionFilial, MinAlertaConfirmacionSede, MinAlertaConfirmacionTecnologia,
        HorasAlertaRecogidaTramite, HorasAlertaTrasladoTramite, MinIntervaloRevisionAlertas, HorasAvisoProblemaTecnologia
    ];

    /// <summary>
    /// Los vencimientos de los códigos, cada uno con su tiempo: sección Códigos QR de Configuración,
    /// no las alertas. En este orden se muestran.
    /// </summary>
    public static readonly string[] DeCodigosQr =
        [MinVencimientoQrChofer, MinVencimientoCodigoSede, MinVencimientoCodigoFilial, MinVencimientoCodigoTecnologia];

    /// <summary>Los tiempos de la sección GLPI que se editan como número (el interruptor no). En este orden se muestran.</summary>
    public static readonly string[] TiemposGlpi =
        [SegEsperaGlpi, SegPausaGlpi, MinIntervaloRevalidacionGlpi, DiasRevalidacionRechazoGlpi];

    /// <summary>Sección Límites de operación de Configuración. En este orden se muestran.</summary>
    public static readonly string[] DeLimites =
        [MaxEnviosPorSalida, MaxEquiposPorAsignacion, MinCaracteresMotivo, DiasHistorialPorDefecto];

    /// <summary>Sección Notificaciones de Configuración.</summary>
    public static readonly string[] DeNotificaciones = [SegActualizacionPantallas, SonidoNotificacionesActivo];

    /// <summary>Sección Plan del día de Configuración.</summary>
    public static readonly string[] DePlanDiario = [PlanDiarioRequerido];
}

/// <summary>
/// Lo que vale cada parámetro de las secciones Límites de operación, Notificaciones (y los tiempos
/// nuevos de Alertas y GLPI) si falta su fila en la base: el mismo valor que tenía fijo el código
/// antes de volverse configurable y que trae el script <c>20261202_MasConfigurables.sql</c>. Así un
/// despliegue a medias (código nuevo sin el script) se comporta igual que antes.
/// </summary>
public static class ParametrosSistemaPorOmision
{
    public const int HorasAvisoProblemaTecnologia = 72;
    public const int MaxEnviosPorSalida = 15;
    public const int MaxEquiposPorAsignacion = 50;
    public const int MinCaracteresMotivo = 3;
    public const int DiasHistorialPorDefecto = 7;
    public const int DiasRevalidacionRechazoGlpi = 1;
    /// <summary>Encendido.</summary>
    public const int SonidoNotificacionesActivo = 1;
    /// <summary>Apagado: sin el script del plan del día, las filiales siguen eligiendo entre todos los choferes.</summary>
    public const int PlanDiarioRequerido = 0;
    /// <summary>Lunes a sábado (bits 0 a 5): el domingo es el único día no laborable.</summary>
    public const int DiasLaborables = 63;
    /// <summary>
    /// Apagado si falta la fila, aunque el script lo siembra encendido: sin el script tampoco existe
    /// dbo.DiasFeriados, y apagado las alertas cuentan reloj como antes sin leer esa tabla.
    /// </summary>
    public const int AlertasSoloTiempoLaboral = 0;
    /// <summary>Los 30 s que tenían fijos casi todas las pantallas.</summary>
    public const int SegActualizacionPantallas = 30;

    /// <summary>Largo máximo de un motivo o comentario. No es configurable: es el tamaño de la columna.</summary>
    public const int MaxCaracteresMotivo = 500;
}
