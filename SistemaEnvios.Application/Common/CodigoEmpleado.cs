namespace SistemaEnvios.Application.Common;

/// <summary>
/// Normalización del código de empleado, en un solo lugar.
/// </summary>
/// <remarks>
/// Es la llave que une al chofer con su usuario de AuthManager (claim <c>code</c> del token), así
/// que el catálogo de choferes y la lectura del token deben compararlo igual: sin espacios a los
/// lados y en mayúsculas. Los ceros a la izquierda se conservan: "00123" y "123" son códigos
/// distintos.
/// </remarks>
public static class CodigoEmpleado
{
    /// <summary>Devuelve el código normalizado, o <c>null</c> si viene vacío o solo con espacios.</summary>
    public static string? Normalizar(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim().ToUpperInvariant();
}
