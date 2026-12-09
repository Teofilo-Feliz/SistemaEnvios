using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// El código vivo de una entrega de Trámite solo lo ven quien la recogió y quien la entregó. El
/// superadministrador (Global) ve el lote pero no su código; si lo pide al renovar, queda
/// registrado (CODIGO_REGENERADO) y ya no puede confirmar esa entrega como Tecnología.
/// </summary>
public sealed class CodigoTramiteSuperadminTests
{
    /// <summary>Posición que AlcanceDePrueba resuelve a Global (superadministrador).</summary>
    private const string RolGlobal = "Programador Senior";
    private const string NombreSuper = "Super Admin";
    private const string NoPuedes = "No puedes confirmar un código que mostraste o generaste tú.";
    private static readonly Guid SuperAdmin = Guid.Parse("5a5a5a5a-0000-4000-8000-0000000000ad");
    private static readonly DateTime Inicio = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Celular = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Pendientes_GlobalAjeno_SinTokenNiCodigo_ConTieneCodigo_ElDuenoLosVe()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: reloj), envio);
        var entrega = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);

        var global = await Super(db, reloj).ObtenerPendientesAsync();
        var dueno = await Tramite(db, reloj: reloj).ObtenerPendientesAsync();

        Assert.True(global.IsSuccess, global.Error);
        var ajeno = Assert.Single(global.Value!.PorConfirmar);
        Assert.Null(ajeno.Token);
        Assert.Null(ajeno.Codigo);
        Assert.True(ajeno.TieneCodigo);
        Assert.False(ajeno.Vencido);
        Assert.Equal(entrega.VenceEn, ajeno.VenceEn);
        var propio = Assert.Single(dueno.Value!.PorConfirmar);
        Assert.Equal(entrega.Token, propio.Token);
        Assert.Equal(entrega.Codigo, propio.Codigo);
        Assert.True(propio.TieneCodigo);
    }

    [Fact]
    public async Task Pendientes_GlobalQueEntrego_VeSuCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        // El superadministrador recogió y entregó él mismo: es su lote.
        await RecogerAsync(db, Super(db), envio);
        var entrega = await EntregarAsync(db, Super(db), envio);

        var r = await Super(db).ObtenerPendientesAsync();

        var lote = Assert.Single(r.Value!.PorConfirmar);
        Assert.Equal(entrega.Token, lote.Token);
        Assert.Equal(entrega.Codigo, lote.Codigo);
    }

    [Fact]
    public async Task Renovar_GlobalAjenoVigente_RegistraEvento_YNoPuedeConfirmar_OtroDeTecnologiaSi()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Tramite(db, reloj: reloj), envios);
        var entrega = await EntregarAsync(db, Tramite(db, reloj: reloj), envios);
        reloj.Avanzar(TimeSpan.FromMinutes(5));

        var mostrado = await Super(db, reloj).RenovarEntregaPorEnvioAsync(envios[0].EnvioId);
        db.ChangeTracker.Clear();

        Assert.True(mostrado.IsSuccess, mostrado.Error);
        // Vigente: el mismo código, pero queda a su nombre en cada envío del lote.
        Assert.Equal(entrega.Token, mostrado.Value!.Token);
        var eventos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), eventos.Select(x => x.EnvioId).Order());
        Assert.All(eventos, x =>
        {
            Assert.Equal(SuperAdmin, x.UsuarioId);
            Assert.Equal(Inicio.AddMinutes(5), x.Fecha);
            Assert.Equal($"Código de entrega mostrado por {NombreSuper} (superadministrador).", x.Observaciones);
        });

        var porQr = await SuperTecnologia(db, reloj).RecibirAsync(await TodoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: entrega.Token), Celular);
        var porCodigo = await SuperTecnologia(db, reloj).RecibirAsync(await TodoAsync(db, ViaRecepcionTramiteEnum.Codigo, envios, codigo: entrega.Codigo), Celular);
        Assert.Equal(ErrorType.Forbidden, porQr.ErrorType);
        Assert.Equal(NoPuedes, porQr.Error);
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        Assert.Equal(NoPuedes, porCodigo.Error);
        Assert.Empty(await db.Recepciones.ToListAsync());

        // Otro de Tecnología (Pedro) sí lo confirma con el mismo código.
        var pedro = await RecepcionTramiteConfirmarTests.Servicio(db, reloj)
            .RecibirAsync(await TodoAsync(db, ViaRecepcionTramiteEnum.Codigo, envios, codigo: entrega.Codigo), Celular);
        Assert.True(pedro.IsSuccess, pedro.Error);
    }

    [Fact]
    public async Task Renovar_GlobalAjenoVencido_GeneraYRegistra_NoPuedeConfirmar_HastaQueTramiteGenereOtro()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: reloj), envio);
        var entrega = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var nuevo = await Super(db, reloj).RenovarEntregaAsync(entrega.Token, liberar: false);
        db.ChangeTracker.Clear();

        Assert.True(nuevo.IsSuccess, nuevo.Error);
        Assert.NotEqual(entrega.Token, nuevo.Value!.Token);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado);
        Assert.Equal(SuperAdmin, evento.UsuarioId);
        Assert.Equal($"Código de entrega generado por {NombreSuper} (superadministrador).", evento.Observaciones);

        var r = await SuperTecnologia(db, reloj).RecibirAsync(await TodoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: nuevo.Value.Token), Celular);
        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(NoPuedes, r.Error);

        // Ese código vence y Trámite genera otro que el superadministrador no vio: ya puede confirmarlo.
        reloj.Avanzar(TimeSpan.FromHours(25));
        var deTramite = await Tramite(db, reloj: reloj).RenovarEntregaAsync(nuevo.Value.Token, liberar: false);
        Assert.True(deTramite.IsSuccess, deTramite.Error);
        db.ChangeTracker.Clear();
        var ahora = await SuperTecnologia(db, reloj).RecibirAsync(await TodoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: deTramite.Value!.Token), Celular);
        Assert.True(ahora.IsSuccess, ahora.Error);
    }

    [Fact]
    public async Task Renovar_ElDueno_NoRegistraEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: reloj), envio);
        var entrega = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);

        var vigente = await Tramite(db, reloj: reloj).RenovarEntregaAsync(entrega.Token, liberar: false);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromHours(25));
        var vencido = await Tramite(db, reloj: reloj).RenovarEntregaPorEnvioAsync(envio.EnvioId);
        db.ChangeTracker.Clear();

        Assert.True(vigente.IsSuccess, vigente.Error);
        Assert.True(vencido.IsSuccess, vencido.Error);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado));
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>El superadministrador del lado de Trámite (ve lotes y renueva).</summary>
    private static TramiteService Super(SistemaEnviosDbContext db, TimeProvider? reloj = null)
    {
        Perfiles(db);
        var contexto = new FakeUserContextConNombre(SuperAdmin, NombreSuper, [RolGlobal]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    /// <summary>El mismo superadministrador, del lado de Tecnología (confirma).</summary>
    private static RecepcionTramiteService SuperTecnologia(SistemaEnviosDbContext db, TimeProvider reloj)
    {
        IUserContext super = new FakeUserContextConNombre(SuperAdmin, NombreSuper, [RolGlobal]);
        return RecepcionTramiteConfirmarTests.Servicio(db, reloj, super);
    }

    private static async Task<RecibirDeTramiteRequest> TodoAsync(
        SistemaEnviosDbContext db, ViaRecepcionTramiteEnum via, Envio[] envios, Guid? token = null, string? codigo = null)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
        {
            var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        }
        return new RecibirDeTramiteRequest { Envios = lista, Via = via, Token = token, Codigo = codigo };
    }
}
