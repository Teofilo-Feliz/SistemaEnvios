using SistemaEnvios.Application.Common;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Common;

/// <summary>
/// El día de República Dominicana (UTC−4, sin horario de verano): el plan del día, el monitor de
/// custodia y todo lo que diga "hoy" lo cuentan igual, nunca con el día UTC ni el del servidor.
/// </summary>
public sealed class DiaRdTests
{
    [Fact]
    public void De_AntesDeLasCuatroUtc_EsElDiaAnterior() =>
        Assert.Equal(new DateOnly(2026, 12, 3), DiaRd.De(new DateTime(2026, 12, 4, 3, 30, 0, DateTimeKind.Utc)));

    [Fact]
    public void De_ALasCuatroUtc_EmpiezaElDia() =>
        Assert.Equal(new DateOnly(2026, 12, 4), DiaRd.De(new DateTime(2026, 12, 4, 4, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void InicioUtc_EsLaMedianocheDeRdEnUtc()
    {
        var inicio = DiaRd.InicioUtc(new DateOnly(2026, 12, 3));

        Assert.Equal(new DateTime(2026, 12, 3, 4, 0, 0), inicio);
        Assert.Equal(DateTimeKind.Utc, inicio.Kind);
    }

    [Fact]
    public void Hoy_UsaElReloj() =>
        Assert.Equal(new DateOnly(2026, 12, 3), DiaRd.Hoy(new RelojDePrueba(new DateTime(2026, 12, 4, 3, 59, 0))));

    [Fact]
    public void Desfase_EsMenosCuatroHoras() => Assert.Equal(TimeSpan.FromHours(-4), DiaRd.Desfase);
}
