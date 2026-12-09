using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Services.Configuracion;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Las alertas en horas cuentan solo el tiempo laboral que dicen ParametrosSistema y
/// dbo.DiasFeriados: un envío que llega el viernes por la tarde no amanece alertado el domingo.
/// Con el interruptor apagado, el tiempo es de reloj, como antes. Las horas se escriben en hora de
/// RD y se pasan a UTC (+4 h).
/// </summary>
public sealed class AlertasTiempoLaboralTests
{
    /// <summary>Lunes a viernes (bits 0 a 4): ni el sábado ni el domingo cuentan.</summary>
    private const int LunesAViernes = 31;

    /// <summary>Viernes 4 de diciembre de 2026, 16:00 en RD.</summary>
    private static readonly DateTime LlegadaViernes = Rd(2026, 12, 4, 16);

    [Fact]
    public async Task SinRecoger_viernesTarde_noAlertaElDomingo()
    {
        // Lunes a viernes: el viernes da 8 h y el fin de semana nada. El domingo a las 18:00 van
        // 8 h laborales (50 de reloj); el lunes a las 18:00, 26.
        var (db, envio) = await LlegadaAsync(activo: 1, LunesAViernes);

        Assert.Equal(0, (await Procesador(db, Rd(2026, 12, 6, 18)).RevisarAsync(default)).AlertasSinRecoger);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger));

        Assert.Equal(1, (await Procesador(db, Rd(2026, 12, 7, 18)).RevisarAsync(default)).AlertasSinRecoger);
        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
    }

    [Fact]
    public async Task SinRecoger_sabadoFeriado_noAlertaElDomingo()
    {
        // Lunes a sábado, con el sábado 5 marcado feriado en dbo.DiasFeriados: igual que arriba.
        var (db, _) = await LlegadaAsync(activo: 1, ParametrosSistemaPorOmision.DiasLaborables);
        db.DiasFeriados.Add(new DiaFeriado { Fecha = new DateOnly(2026, 12, 5), Nombre = "Feriado de prueba" });
        await db.SaveChangesAsync();

        Assert.Equal(0, (await Procesador(db, Rd(2026, 12, 6, 18)).RevisarAsync(default)).AlertasSinRecoger);
        Assert.Equal(1, (await Procesador(db, Rd(2026, 12, 7, 18)).RevisarAsync(default)).AlertasSinRecoger);
    }

    [Fact]
    public async Task ModoApagado_alertaComoHoy()
    {
        var (db, envio) = await LlegadaAsync(activo: 0, LunesAViernes);

        Assert.Equal(1, (await Procesador(db, Rd(2026, 12, 6, 18)).RevisarAsync(default)).AlertasSinRecoger);
        Assert.Equal(envio.EnvioId, (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger)).EnvioId);
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>Envío que llegó a Transportación el viernes a las 16:00, alerta de recogida a 24 h.</summary>
    private static async Task<(SistemaEnviosDbContext, Envio)> LlegadaAsync(int activo, int diasLaborables)
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.HorasAlertaRecogidaTramite, 24);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.AlertasSoloTiempoLaboral, activo);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasLaborables, diasLaborables);
        var envio = await AlertasTramiteTests.EnTransportacionDesdeAsync(e, LlegadaViernes);
        return (db, envio);
    }

    private static ProcesadorAlertasCustodia Procesador(SistemaEnviosDbContext db, DateTime ahoraUtc)
    {
        db.ChangeTracker.Clear();
        return ProcesadorAlertasCustodiaTests.Procesador(db, new RelojDePrueba(ahoraUtc));
    }

    /// <summary>Una hora de RD expresada en UTC (RD = UTC−4).</summary>
    private static DateTime Rd(int anio, int mes, int dia, int hora) =>
        new DateTime(anio, mes, dia, hora, 0, 0, DateTimeKind.Utc).AddHours(4);
}
