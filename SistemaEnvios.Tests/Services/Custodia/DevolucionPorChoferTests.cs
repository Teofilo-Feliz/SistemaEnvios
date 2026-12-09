using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Un envío que el chofer rechazó vuelve a la filial, y eso tiene que distinguirse del "En filial"
/// de cuando se creó (visto en QA con ENV-2026-11-001019).
/// </summary>
public sealed class DevolucionPorChoferTests
{
    [Fact]
    public async Task Historial_MarcaElRegresoPorRechazo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RechazadoAsync(e);

        var r = await new HistorialEstadoEnvioService(db, Alcance(db))
            .ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple { PageSize = 100 });

        var pasos = r.Value!.Items.ToList();
        Assert.Null(pasos.Single(x => x.EstadoEnvioId == e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId).Devolucion);
        var regreso = pasos.Last();
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, regreso.EstadoEnvioId);
        Assert.Equal(TiposDevolucion.Rechazo, regreso.Devolucion);
    }

    [Fact]
    public async Task Historial_SinRechazo_NoMarcaNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Entregas(db).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await new HistorialEstadoEnvioService(db, Alcance(db))
            .ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple { PageSize = 100 });

        Assert.All(r.Value!.Items, x => Assert.Null(x.Devolucion));
    }

    [Fact]
    public async Task ListaDeEnvios_MarcaElDevueltoPorChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var devuelto = await RechazadoAsync(e);
        var normal = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Envios(db).ConsultarAsync(new ConsultarEnviosRequest { PageSize = 50 });

        var filas = r.Value!.Items.ToDictionary(x => x.EnvioId);
        Assert.True(filas[devuelto.EnvioId].DevueltoPorChofer);
        Assert.False(filas[normal.EnvioId].DevueltoPorChofer);
    }

    /// <summary>
    /// Si el envío siguió por otro camino (p. ej. pasó a transporte privado), ya no está "devuelto":
    /// la etiqueta no puede quedarse pegada para siempre (revisión de la Fase 2).
    /// </summary>
    [Fact]
    public async Task ListaDeEnvios_YaNoEstaEnElOrigen_NoEstaDevuelto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RechazadoAsync(e);
        (await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId)).EstadoEnvioId = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId;
        await db.SaveChangesAsync();

        var r = await Envios(db).ConsultarAsync(new ConsultarEnviosRequest { PageSize = 50 });

        Assert.False(r.Value!.Items.Single(x => x.EnvioId == envio.EnvioId).DevueltoPorChofer);
    }

    /// <summary>Si la filial lo vuelve a entregar, deja de estar "devuelto".</summary>
    [Fact]
    public async Task ListaDeEnvios_EntregadoDeNuevo_YaNoEstaDevuelto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RechazadoAsync(e);
        await Entregas(db).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await Envios(db).ConsultarAsync(new ConsultarEnviosRequest { PageSize = 50 });

        Assert.False(r.Value!.Items.Single(x => x.EnvioId == envio.EnvioId).DevueltoPorChofer);
    }

    private static async Task<Envio> RechazadoAsync(EscenarioCustodia e)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = (await Entregas(e.Db).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest())).Value!;
        var chofer = new ChoferService(e.Db, new UnitOfWork(e.Db),
            new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(e.Db), new RegistroCustodia(e.Db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
        var r = await chofer.RechazarEntregaAsync(entrega.TokenQr,
            new RechazarEntregaRequest { Motivo = "Falta la fuente" }, new DatosDispositivo(null, null, null, null));
        Assert.True(r.IsSuccess, r.Error);
        return envio;
    }

    private static EntregaChoferService Entregas(SistemaEnviosDbContext db) =>
        EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial));

    private static Application.Interfaces.Security.IAlcanceEnvios Alcance(SistemaEnviosDbContext db) =>
        AlcanceDePrueba.Crear(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial));

    internal static EnvioService Envios(SistemaEnviosDbContext db)
    {
        var usuario = FakeUserContext.Global(EscenarioCustodia.UsuarioFilial);
        return new EnvioService(
            new GenericRepository<Envio>(db), db, new UnitOfWork(db),
            new CrearEnvioRequestValidator(), new ActualizarEnvioRequestValidator(),
            usuario, AlcanceDePrueba.Crear(db, usuario),
            new CasoEquipoService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario)),
            ValidadorTicketDePrueba.QueAcepta(), SemaforoDePrueba.Crear(db));
    }
}
