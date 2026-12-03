namespace SistemaEnvios.Application.Common;

/// <summary>
/// Normalización y descripción de la placa de un vehículo, en un solo lugar.
/// </summary>
/// <remarks>
/// La placa es la llave del vehículo: se guarda y se compara sin ningún espacio (ni a los lados ni
/// en medio) y en mayúsculas, para que "a 123 456" y "A123456" sean la misma. Los guiones se
/// conservan.
/// </remarks>
public static class PlacaVehiculo
{
    /// <summary>Devuelve la placa normalizada, o <c>null</c> si viene vacía o solo con espacios.</summary>
    public static string? Normalizar(string? placa) =>
        string.IsNullOrWhiteSpace(placa)
            ? null
            : string.Concat(placa.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>"A123456 · Toyota Hilux"; sin marca ni modelo, solo la placa; sin placa, <c>null</c>.</summary>
    public static string? Descripcion(string? placa, string? marca, string? modelo)
    {
        if (string.IsNullOrWhiteSpace(placa)) return null;
        var vehiculo = string.Join(' ', new[] { marca, modelo }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        return vehiculo.Length == 0 ? placa : $"{placa} · {vehiculo}";
    }
}
