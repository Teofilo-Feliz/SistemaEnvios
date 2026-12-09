using SistemaEnvios.Application.Common;

namespace SistemaEnvios.Tests.Common;

/// <summary>
/// Las alertas en horas cuentan solo el tiempo laboral: los días no laborables y los feriados no
/// suman, completos de 00:00 a 24:00 en hora de RD. Las horas de las pruebas se escriben en hora
/// de RD y se pasan a UTC (+4 h) con <see cref="Rd"/>.
/// </summary>
public sealed class TiempoLaboralTests
{
    /// <summary>Lunes a sábado (bits 0 a 5).</summary>
    private const int LunesASabado = 63;

    private static readonly CalendarioLaboral SinFeriados = Calendario();

    [Fact]
    public void Apagado_restaHorasDeReloj()
    {
        var ahora = Rd(2026, 12, 7, 10);

        Assert.Equal(ahora.AddHours(-24),
            TiempoLaboral.RetrocederHorasLaborales(ahora, 24, new CalendarioLaboral(false, LunesASabado, new HashSet<DateOnly>())));
    }

    [Fact]
    public void Domingo_noCuenta() =>
        // Lunes 7 a las 10:00: 10 h del lunes, el domingo 6 no suma, 14 h del sábado 5.
        Assert.Equal(Rd(2026, 12, 5, 10), TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 7, 10), 24, SinFeriados));

    [Fact]
    public void Feriado_noCuenta() =>
        Assert.Equal(Rd(2026, 12, 5, 10),
            TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 8, 10), 24, Calendario(new DateOnly(2026, 12, 7))));

    [Fact]
    public void FeriadoEnDomingo_noDescuentaDosVeces() =>
        Assert.Equal(Rd(2026, 12, 5, 10),
            TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 7, 10), 24, Calendario(new DateOnly(2026, 12, 6))));

    [Fact]
    public void FeriadosSeguidos() =>
        // 10 h del lunes 28, el domingo 27 libre, 24 h del sábado 26, los feriados 25 y 24 no suman
        // y 14 h del miércoles 23.
        Assert.Equal(Rd(2026, 12, 23, 10),
            TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 28, 10), 48,
                Calendario(new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 25))));

    [Fact]
    public void SabadoLaborable_cuentaCompleto() =>
        Assert.Equal(Rd(2026, 12, 5, 19), TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 6, 15), 5, SinFeriados));

    [Fact]
    public void CruceDeMedianoche_entreDiasLaborables() =>
        // Martes 8 a las 02:00: 2 h del martes y 3 h del lunes.
        Assert.Equal(Rd(2026, 12, 7, 21), TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 8, 2), 5, SinFeriados));

    [Fact]
    public void MascaraCero_actuaComoApagado()
    {
        var ahora = Rd(2026, 12, 7, 10);
        var cal = new CalendarioLaboral(true, 0, new HashSet<DateOnly>());

        Assert.Equal(ahora.AddHours(-24), TiempoLaboral.RetrocederHorasLaborales(ahora, 24, cal));
        Assert.Equal(TimeSpan.FromHours(30), TiempoLaboral.Transcurrido(Rd(2026, 12, 5, 20), Rd(2026, 12, 7, 2), cal));
    }

    [Fact]
    public void Retroceder_DevuelveUtc() =>
        Assert.Equal(DateTimeKind.Utc, TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 7, 10), 24, SinFeriados).Kind);

    [Fact]
    public void Transcurrido_saltaDomingo() =>
        // 4 h del sábado y 2 h del lunes.
        Assert.Equal(TimeSpan.FromHours(6), TiempoLaboral.Transcurrido(Rd(2026, 12, 5, 20), Rd(2026, 12, 7, 2), SinFeriados));

    [Fact]
    public void Transcurrido_Apagado_esTiempoDeReloj() =>
        Assert.Equal(TimeSpan.FromHours(30), TiempoLaboral.Transcurrido(Rd(2026, 12, 5, 20), Rd(2026, 12, 7, 2),
            new CalendarioLaboral(false, LunesASabado, new HashSet<DateOnly>())));

    [Fact]
    public void Transcurrido_HastaAntesQueDesde_esCero() =>
        Assert.Equal(TimeSpan.Zero, TiempoLaboral.Transcurrido(Rd(2026, 12, 7, 2), Rd(2026, 12, 5, 20), SinFeriados));

    [Fact]
    public void Transcurrido_EsLoInversoDeRetroceder()
    {
        var ahora = Rd(2026, 12, 28, 10);
        var cal = Calendario(new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 25));

        Assert.Equal(TimeSpan.FromHours(48), TiempoLaboral.Transcurrido(TiempoLaboral.RetrocederHorasLaborales(ahora, 48, cal), ahora, cal));
    }

    [Fact]
    public void CalendarioSinTiempoLaboral_seDetieneEnElTope()
    {
        // Solo el lunes es laborable y todos los lunes de más de un año atrás son feriado: no hay
        // tiempo laboral que encontrar. El recorrido para a los 400 días en vez de no terminar.
        var hoy = new DateOnly(2026, 12, 8);
        var lunes = Enumerable.Range(0, 70).Select(i => new DateOnly(2026, 12, 7).AddDays(-7 * i)).ToHashSet();
        var soloLunes = new CalendarioLaboral(true, 0b000_0001, lunes);

        var limite = TiempoLaboral.RetrocederHorasLaborales(Rd(2026, 12, 8, 10), 24, soloLunes);

        Assert.Equal(DiaRd.InicioUtc(hoy.AddDays(-399)), limite);
    }

    /// <summary>Una hora de RD expresada en UTC (RD = UTC−4).</summary>
    private static DateTime Rd(int anio, int mes, int dia, int hora) =>
        new DateTime(anio, mes, dia, hora, 0, 0, DateTimeKind.Utc).AddHours(4);

    private static CalendarioLaboral Calendario(params DateOnly[] feriados) => new(true, LunesASabado, feriados.ToHashSet());
}
