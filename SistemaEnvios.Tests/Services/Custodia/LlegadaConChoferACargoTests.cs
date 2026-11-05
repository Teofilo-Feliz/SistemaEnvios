using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Mientras el chofer tiene el envío, solo él puede darlo por entregado en la sede. Transportación
/// no puede registrar la llegada en su nombre: el sistema tiene que decir siempre quién tiene los
/// equipos, y una llegada registrada sin el chofer cierra su custodia sin que él entregue nada.
/// Los envíos del flujo anterior (sin chofer a cargo en la custodia nueva) siguen como antes.
/// </summary>
public sealed class LlegadaConChoferACargoTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-00000000000a");

    [Fact]
    public async Task ConfirmarLlegada_ConChoferACargo_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var asignacion = await ConfirmadaAsync(e, envio);

        var r = await Estados(db).ConfirmarLlegadaTransportacionAsync(envio.EnvioId);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("Ramón Castillo", r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        await db.Entry(asignacion).ReloadAsync();
        Assert.True(asignacion.Activa);
        Assert.Empty(await db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task ConfirmarLlegada_EnvioDelFlujoAnterior_SigueFuncionando()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Estados(db).ConfirmarLlegadaTransportacionAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task BandejaDeLlegadas_NoMuestraLoQueTieneElChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var conChofer = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await ConfirmadaAsync(e, conChofer);
        var anterior = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntregadoAlFlujoAnteriorAsync(db);

        var r = await Transportes(db).ListarPendientesDeLlegadaAsync(new ParametrosPaginaSimple());

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(anterior.EnvioId, Assert.Single(r.Value!.Items).EnvioId);
    }

    [Fact]
    public async Task Envio_InformaSiUnChoferLoTieneACargo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var conChofer = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await ConfirmadaAsync(e, conChofer);
        var sinChofer = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var envios = DevolucionPorChoferTests.Envios(db);

        var detalle = await envios.ObtenerAsync(conChofer.EnvioId);
        var lista = await envios.ConsultarAsync(new ConsultarEnviosRequest { PageSize = 50 });

        Assert.True(detalle.Value!.ChoferACargo);
        var filas = lista.Value!.Items.ToDictionary(x => x.EnvioId);
        Assert.True(filas[conChofer.EnvioId].ChoferACargo);
        Assert.False(filas[sinChofer.EnvioId].ChoferACargo);
    }

    private static async Task<AsignacionChofer> ConfirmadaAsync(EscenarioCustodia e, Envio envio)
    {
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return a;
    }

    /// <summary>La bandeja solo lista lo que tiene fecha de entrega y la entrega confirmada.</summary>
    private static async Task EntregadoAlFlujoAnteriorAsync(SistemaEnviosDbContext db)
    {
        foreach (var interno in await db.TransportesInternos.ToListAsync())
        {
            interno.FechaEntregaTransportacion = DateTime.UtcNow;
            interno.EntregaConfirmada = true;
        }
        await db.SaveChangesAsync();
    }

    private static Application.Interfaces.Security.IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), Transportacion(), AlcanceDePrueba.Crear(db, Transportacion()));

    private static TransporteService Transportes(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
            Transportacion(), AlcanceDePrueba.Crear(db, Transportacion()));
}
