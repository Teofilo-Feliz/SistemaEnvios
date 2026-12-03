using SistemaEnvios.Application.Common;

namespace SistemaEnvios.Tests.Common;

/// <summary>
/// La placa es la llave del vehículo: se guarda y se compara sin ningún espacio y en mayúsculas,
/// para que "a 123 456" y "A123456" sean la misma.
/// </summary>
public sealed class PlacaVehiculoTests
{
    [Theory]
    [InlineData(" a 123 456 ", "A123456")]
    [InlineData("ab-12", "AB-12")]
    public void NormalizaSinEspaciosYEnMayusculas(string placa, string esperado) =>
        Assert.Equal(esperado, PlacaVehiculo.Normalizar(placa));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VaciaEsNull(string? placa) => Assert.Null(PlacaVehiculo.Normalizar(placa));

    [Fact]
    public void Descripcion_PlacaMarcaYModelo() =>
        Assert.Equal("A1 · Toyota Hilux", PlacaVehiculo.Descripcion("A1", "Toyota", "Hilux"));

    [Fact]
    public void Descripcion_SinMarcaNiModelo_SoloPlaca() =>
        Assert.Equal("A1", PlacaVehiculo.Descripcion("A1", null, null));

    [Fact]
    public void Descripcion_SinPlaca_Null() =>
        Assert.Null(PlacaVehiculo.Descripcion(null, "Toyota", "Hilux"));
}
