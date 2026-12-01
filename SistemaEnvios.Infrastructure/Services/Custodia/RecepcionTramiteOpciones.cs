namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Sección "RecepcionTramite" de appsettings.
/// </summary>
public sealed class RecepcionTramiteOpciones
{
    public const string Seccion = "RecepcionTramite";

    /// <summary>
    /// Deja que quien entregó (o el dueño del traslado) confirme su propia entrega en Tecnología.
    /// Solo para probar con un único usuario: lo enciende appsettings.Development.json y en
    /// cualquier otro ambiente queda apagado, que es la regla (nadie se confirma a sí mismo).
    /// </summary>
    public bool PermitirConfirmarEntregaPropia { get; set; }
}
