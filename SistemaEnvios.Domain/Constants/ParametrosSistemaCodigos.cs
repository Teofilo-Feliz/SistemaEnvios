namespace SistemaEnvios.Domain.Constants;

/// <summary>Códigos de ParametrosSistema. Los valores los edita el superadministrador.</summary>
public static class ParametrosSistemaCodigos
{
    /// <summary>Minutos desde el primer escaneo sin confirmar para alertar.</summary>
    public const string MinAlertaEscaneo = "MIN_ALERTA_ESCANEO";

    /// <summary>Horas para que venza un QR que nadie escaneó.</summary>
    public const string HorasVencimientoQr = "HORAS_VENCIMIENTO_QR";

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

    /// <summary>Los parámetros que pertenecen a la sección GLPI y no a las alertas de custodia.</summary>
    public static readonly string[] DeGlpi = [GlpiValidacionActiva, MinIntervaloRevalidacionGlpi, SegEsperaGlpi, SegPausaGlpi];

    /// <summary>Los tiempos de la sección GLPI que se editan como número (el interruptor no).</summary>
    public static readonly string[] TiemposGlpi = [SegEsperaGlpi, SegPausaGlpi, MinIntervaloRevalidacionGlpi];
}
