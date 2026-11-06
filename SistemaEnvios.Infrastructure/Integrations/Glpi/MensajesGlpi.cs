namespace SistemaEnvios.Infrastructure.Integrations.Glpi;

/// <summary>
/// Lo que se le dice a la persona cuando GLPI falla. Un solo texto, genérico y con a quién
/// acudir: el detalle técnico (tiempo agotado, sin conexión, circuito abierto) va al registro,
/// no a la pantalla, porque a quien está creando un envío no le sirve para nada.
/// </summary>
public static class MensajesGlpi
{
    public const string NoResponde =
        "El sistema gestor de tickets no responde. Por favor, comuníquese con Tecnología.";
}
