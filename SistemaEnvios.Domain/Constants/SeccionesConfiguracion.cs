namespace SistemaEnvios.Domain.Constants;

/// <summary>Las secciones del módulo de Configuración, tal como se filtran en su historial.</summary>
public static class SeccionesConfiguracion
{
    public const string Alertas = "ALERTAS";
    public const string Glpi = "GLPI";
    public const string TransportePrivado = "TRANSPORTE_PRIVADO";
    public const string TiposEquipo = "TIPOS_EQUIPO";
    public const string TiposIncidencia = "TIPOS_INCIDENCIA";

    public static readonly string[] Todas = [Alertas, Glpi, TransportePrivado, TiposEquipo, TiposIncidencia];
}
