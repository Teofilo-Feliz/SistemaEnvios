using SistemaEnvios.Application.Common;

namespace SistemaEnvios.Tests.Common;

/// <summary>
/// El código de empleado es la llave que une al chofer con su usuario de AuthManager. Se compara
/// siempre normalizado igual: sin espacios a los lados y en mayúsculas, sin tocar los ceros.
/// </summary>
public sealed class CodigoEmpleadoTests
{
    [Theory]
    [InlineData(" 3007 ", "3007")]
    [InlineData("emp-4101", "EMP-4101")]
    [InlineData("00123", "00123")]
    public void NormalizaQuitandoEspaciosYEnMayusculasSinTocarLosCeros(string codigo, string esperado) =>
        Assert.Equal(esperado, CodigoEmpleado.Normalizar(codigo));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VacioOSoloEspaciosEsNulo(string? codigo) =>
        Assert.Null(CodigoEmpleado.Normalizar(codigo));
}
