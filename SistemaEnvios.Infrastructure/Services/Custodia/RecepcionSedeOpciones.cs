namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Sección "RecepcionSede" de appsettings.
/// </summary>
public sealed class RecepcionSedeOpciones
{
    public const string Seccion = "RecepcionSede";

    /// <summary>
    /// Deja que un chofer que también es de Transportación confirme su propia entrega en la sede.
    /// Solo para probar con un único usuario chofer: lo enciende appsettings.Development.json y en
    /// cualquier otro ambiente queda apagado, que es la regla (nadie se confirma a sí mismo).
    /// </summary>
    public bool PermitirConfirmarEntregaPropia { get; set; }
}
