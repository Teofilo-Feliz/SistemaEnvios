using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cada QR o código tiene su tiempo en minutos (sección Códigos QR,
/// 20261202_CodigosQrConfigurables.sql) y guarda su vencimiento al generarse.
/// </summary>
public sealed class VigenciaCodigoTests
{
    private static readonly DateTime Desde = new(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constantes_CuatroCodigosEnSuSeccion()
    {
        Assert.Equal("MIN_VENCIMIENTO_QR_CHOFER", ParametrosSistemaCodigos.MinVencimientoQrChofer);
        Assert.Equal("MIN_VENCIMIENTO_CODIGO_SEDE", ParametrosSistemaCodigos.MinVencimientoCodigoSede);
        Assert.Equal("MIN_VENCIMIENTO_CODIGO_FILIAL", ParametrosSistemaCodigos.MinVencimientoCodigoFilial);
        Assert.Equal("MIN_VENCIMIENTO_CODIGO_TECNOLOGIA", ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia);
        Assert.Equal(
            [ParametrosSistemaCodigos.MinVencimientoQrChofer, ParametrosSistemaCodigos.MinVencimientoCodigoSede,
                ParametrosSistemaCodigos.MinVencimientoCodigoFilial, ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia],
            ParametrosSistemaCodigos.DeCodigosQr);
        Assert.Empty(ParametrosSistemaCodigos.DeCodigosQr.Intersect(ParametrosSistemaCodigos.DeGlpi));
        Assert.Equal("CODIGOS_QR", SeccionesConfiguracion.CodigosQr);
        Assert.Contains(SeccionesConfiguracion.CodigosQr, SeccionesConfiguracion.Todas);
    }

    [Fact]
    public void Modelo_TieneLosTresVencimientosGuardados()
    {
        // Construir el modelo no abre conexión: corre sin SQL Server.
        using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options);
        var modelo = db.GetService<IDesignTimeModel>().Model;
        var asignacion = modelo.FindEntityType(typeof(AsignacionChofer))!;
        var traslado = modelo.FindEntityType(typeof(TrasladoTramite))!;

        foreach (var propiedad in new[]
                 {
                     asignacion.FindProperty(nameof(AsignacionChofer.VenceQr))!,
                     asignacion.FindProperty(nameof(AsignacionChofer.VenceCodigoEntregaSede))!,
                     traslado.FindProperty(nameof(TrasladoTramite.VenceCodigoEntrega))!
                 })
        {
            Assert.Equal(typeof(DateTime?), propiedad.ClrType);
            Assert.True(propiedad.IsNullable);
        }
    }

    [Fact]
    public async Task Minutos_SinParametro_UnDia()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        Assert.Equal(1440, await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, default));
    }

    [Fact]
    public async Task Minutos_CadaCodigoLeeElSuyo()
    {
        await using var db = await ParametrosSistemaServiceTests.ContextoAsync();
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoSede)).Valor = 30;
        await db.SaveChangesAsync();

        Assert.Equal(30, await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, default));
        Assert.Equal(1440, await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, default));
        Assert.Equal(1440, await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, default));
    }

    [Fact]
    public void Vence_ElGuardadoManda_SinGuardadoCuentaDesdeLaFecha()
    {
        var guardado = Desde.AddHours(3);

        Assert.Equal(guardado, VigenciaCodigo.Vence(guardado, Desde, 10));
        Assert.Equal(Desde.AddMinutes(10), VigenciaCodigo.Vence(null, Desde, 10));
        Assert.Null(VigenciaCodigo.Vence(null, null, 10));
    }

    [Fact]
    public void Vigente_EnElInstanteExactoYaNoVale()
    {
        var vence = Desde.AddMinutes(5);

        Assert.True(VigenciaCodigo.Vigente(vence, vence.AddTicks(-1)));
        Assert.False(VigenciaCodigo.Vigente(vence, vence));
        Assert.False(VigenciaCodigo.Vigente((DateTime?)null, Desde));
    }

    [Theory]
    [InlineData(5, "5 min")]
    [InlineData(30, "30 min")]
    [InlineData(60, "1 h")]
    [InlineData(90, "1 h 30 min")]
    [InlineData(120, "2 h")]
    [InlineData(1440, "1 día")]
    [InlineData(1500, "25 h")]
    [InlineData(10080, "7 días")]
    public void Texto_Legible(int minutos, string esperado) =>
        Assert.Equal(esperado, VigenciaCodigo.Texto(minutos));
}
