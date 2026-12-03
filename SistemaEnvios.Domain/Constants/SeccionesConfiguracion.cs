namespace SistemaEnvios.Domain.Constants;

/// <summary>Las secciones del módulo de Configuración, tal como se filtran en su historial.</summary>
public static class SeccionesConfiguracion
{
    public const string Alertas = "ALERTAS";
    public const string Glpi = "GLPI";
    public const string TransportePrivado = "TRANSPORTE_PRIVADO";
    public const string TiposEquipo = "TIPOS_EQUIPO";
    public const string TiposIncidencia = "TIPOS_INCIDENCIA";
    /// <summary>Cuánto vale cada QR o código (ParametrosSistemaCodigos.DeCodigosQr).</summary>
    public const string CodigosQr = "CODIGOS_QR";

    /// <summary>Topes y mínimos de la operación (ParametrosSistemaCodigos.DeLimites).</summary>
    public const string Limites = "LIMITES";
    /// <summary>El sonido de las notificaciones (ParametrosSistemaCodigos.DeNotificaciones).</summary>
    public const string Notificaciones = "NOTIFICACIONES";
    /// <summary>El interruptor del plan del día (ParametrosSistemaCodigos.DePlanDiario).</summary>
    public const string PlanDiario = "PLAN_DIARIO";

    public static readonly string[] Todas =
        [Alertas, Glpi, TransportePrivado, TiposEquipo, TiposIncidencia, CodigosQr, Limites, Notificaciones, PlanDiario];
}
