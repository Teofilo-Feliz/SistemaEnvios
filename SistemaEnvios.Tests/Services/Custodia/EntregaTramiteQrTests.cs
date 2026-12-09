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

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// "Entregué en Tecnología" ya no basta: deja un token (QR) y un código corto por lote que soporte
/// técnico usa para confirmar. Trámite puede volver a mostrarlos y renovarlos si vencieron.
/// </summary>
public sealed class EntregaTramiteQrTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string Ana = "Ana Mercedes Peña";
    private const string Luis = "Luis Almonte";
    /// <summary>Posición que AlcanceDePrueba resuelve a Global (superadministrador).</summary>
    private const string RolGlobal = "Programador Senior";
    private static readonly Guid SuperAdmin = Guid.Parse("5a5a5a5a-0000-4000-8000-0000000000ad");
    private const string Alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private static readonly DateTime Inicio = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Entregar_Lote_UnTokenYCodigoParaTodos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(2), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Servicio(db), envios);
        var reloj = new RelojDePrueba(Inicio);

        var r = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envios), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(Guid.Empty, r.Value!.Token);
        Assert.Equal(6, r.Value.Codigo.Length);
        Assert.All(r.Value.Codigo, c => Assert.Contains(c, Alfabeto));
        // El front actual sigue leyendo cuántos y cuáles.
        Assert.Equal(2, r.Value.Entregados);
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value.NumerosEnvio);
        db.ChangeTracker.Clear();
        var traslados = await db.TrasladosTramite.ToListAsync();
        Assert.Equal(2, traslados.Count);
        Assert.All(traslados, x =>
        {
            Assert.Equal(r.Value.Token, x.TokenEntrega);
            Assert.Equal(r.Value.Codigo, x.CodigoEntrega);
            Assert.Equal(Inicio, x.FechaCodigoEntrega);
            Assert.Equal(Inicio, x.FechaEntrega);
        });
    }

    [Fact]
    public async Task Entregar_VenceEnSegunMinVencimientoCodigoTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        await ParametroMinutosAsync(db, 6 * 60);

        var r = await Servicio(db, reloj: new RelojDePrueba(Inicio)).EntregarAsync(Entrega(envio), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Inicio.AddHours(6), r.Value!.VenceEn);
    }

    [Fact]
    public async Task EntregarEnNombre_GeneraSuPropioToken()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var mio = await e.EnvioEnTransportacionAsync(1);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), mio);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        var propio = await Servicio(db).EntregarAsync(Entrega(mio), Telefono);
        Assert.True(propio.IsSuccess, propio.Error);
        db.ChangeTracker.Clear();

        var r = await Servicio(db, reloj: new RelojDePrueba(Inicio)).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(1, r.Value!.Entregados);
        Assert.Equal([deLuis.NumeroEnvio], r.Value.NumerosEnvio);
        Assert.NotEqual(propio.Value!.Token, r.Value.Token);
        Assert.Equal(Inicio.AddMinutes(VigenciaCodigo.MinutosPorOmision), r.Value.VenceEn);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.SingleAsync(x => x.EnvioId == deLuis.EnvioId);
        Assert.Equal(r.Value.Token, traslado.TokenEntrega);
        Assert.Equal(r.Value.Codigo, traslado.CodigoEntrega);
        Assert.Equal(Inicio, traslado.FechaCodigoEntrega);
    }

    [Fact]
    public async Task Renovar_Vigente_DevuelveElMismo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Servicio(db), envios);
        await ParametroMinutosAsync(db, 2 * 60);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envios), Telefono);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(90));

        var r = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(entrega.Value.Token, r.Value!.Token);
        Assert.Equal(entrega.Value.Codigo, r.Value.Codigo);
        Assert.Equal(Inicio.AddHours(2), r.Value.VenceEn);
        Assert.Equal(2, r.Value.Entregados);
        Assert.Equal(envios.Select(x => x.NumeroEnvio).Order(), r.Value.NumerosEnvio.Order());
        db.ChangeTracker.Clear();
        Assert.All(await db.TrasladosTramite.ToListAsync(), x => Assert.Equal(Inicio, x.FechaCodigoEntrega));
    }

    [Fact]
    public async Task Renovar_TokenVencido_GeneraOtro()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Servicio(db), envios);
        await ParametroMinutosAsync(db, 2 * 60);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envios), Telefono);
        db.ChangeTracker.Clear();
        // En el instante exacto del vencimiento ya no vale.
        reloj.Avanzar(TimeSpan.FromHours(2));

        var r = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(entrega.Value.Token, r.Value!.Token);
        Assert.Equal(6, r.Value.Codigo.Length);
        Assert.All(r.Value.Codigo, c => Assert.Contains(c, Alfabeto));
        Assert.Equal(reloj.Ahora.AddHours(2), r.Value.VenceEn);
        Assert.Equal(2, r.Value.Entregados);
        db.ChangeTracker.Clear();
        var traslados = await db.TrasladosTramite.ToListAsync();
        Assert.All(traslados, x =>
        {
            Assert.Equal(r.Value.Token, x.TokenEntrega);
            Assert.Equal(r.Value.Codigo, x.CodigoEntrega);
            Assert.Equal(reloj.Ahora, x.FechaCodigoEntrega);
            // Cuándo lo dejó de verdad no cambia.
            Assert.Equal(Inicio, x.FechaEntrega);
        });
        // El token viejo ya no sirve para renovar.
        var viejo = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value.Token, liberar: false);
        Assert.Equal(ErrorType.NotFound, viejo.ErrorType);
    }

    [Fact]
    public async Task Renovar_OtroUsuarioDeTramite_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        var entrega = await Servicio(db).EntregarAsync(Entrega(envio), Telefono);
        db.ChangeTracker.Clear();

        var r = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);
        var porEnvio = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RenovarEntregaPorEnvioAsync(envio.EnvioId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("Solo quien entregó puede volver a mostrar este código.", r.Error);
        Assert.Equal(ErrorType.Forbidden, porEnvio.ErrorType);
        Assert.Equal("Solo quien entregó puede volver a mostrar este código.", porEnvio.Error);
    }

    [Fact]
    public async Task Renovar_DuenoDelTrasladoCuandoEntregoOtro_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        var entrega = await Servicio(db).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();

        // Luis (el dueño del traslado) y Ana (quien entregó en su nombre) pueden volver a mostrarlo.
        var dueno = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);
        var quienEntrego = await Servicio(db).RenovarEntregaAsync(entrega.Value.Token, liberar: false);

        Assert.True(dueno.IsSuccess, dueno.Error);
        Assert.Equal(entrega.Value.Token, dueno.Value!.Token);
        Assert.Equal(entrega.Value.Codigo, dueno.Value.Codigo);
        Assert.True(quienEntrego.IsSuccess, quienEntrego.Error);
        Assert.Equal(entrega.Value.Token, quienEntrego.Value!.Token);
    }

    /// <summary>
    /// El superadministrador (Global) puede refrescar el código de un lote ajeno: sin código
    /// Tecnología no lo recibe, y quien entregó puede no estar. Por token y por envío.
    /// </summary>
    [Fact]
    public async Task Renovar_Global_LoteDeOtro_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var otro = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio, otro);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envio), Telefono);
        var entregaOtro = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(otro), Telefono);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromHours(25));
        TramiteService Global() => Servicio(db, SuperAdmin, "Super Admin", rol: RolGlobal, reloj: reloj);

        var porToken = await Global().RenovarEntregaAsync(entrega.Value!.Token, liberar: false);
        db.ChangeTracker.Clear();
        var porEnvio = await Global().RenovarEntregaPorEnvioAsync(otro.EnvioId);

        Assert.True(porToken.IsSuccess, porToken.Error);
        Assert.NotEqual(entrega.Value.Token, porToken.Value!.Token);
        Assert.Equal(Inicio.AddHours(25).AddMinutes(1440), porToken.Value.VenceEn);
        Assert.True(porEnvio.IsSuccess, porEnvio.Error);
        Assert.NotEqual(entregaOtro.Value!.Token, porEnvio.Value!.Token);
        db.ChangeTracker.Clear();
        // El traslado sigue siendo de Ana: renovar no cambia quién entregó.
        Assert.All(await db.TrasladosTramite.ToListAsync(), x =>
        {
            Assert.Equal(EscenarioCustodia.UsuarioTramite, x.UsuarioId);
            Assert.Null(x.EntregadoPorUsuarioId);
        });
    }

    [Fact]
    public async Task Renovar_YaRecibido_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        var entrega = await Servicio(db).EntregarAsync(Entrega(envio), Telefono);
        db.ChangeTracker.Clear();
        // Tecnología lo recibió: el envío sale de ENTREGADO_TECNOLOGIA y el traslado se cierra.
        var recibido = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recibido.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
        (await db.TrasladosTramite.SingleAsync()).Activo = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);
        var porEnvio = await Servicio(db).RenovarEntregaPorEnvioAsync(envio.EnvioId);
        var inexistente = await Servicio(db).RenovarEntregaAsync(Guid.NewGuid(), liberar: false);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("Esta entrega ya no está por confirmar.", r.Error);
        Assert.Equal(ErrorType.NotFound, porEnvio.ErrorType);
        Assert.Equal("Esta entrega ya no está por confirmar.", porEnvio.Error);
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
    }

    [Fact]
    public async Task RenovarPorEnvio_SinToken_LoGenera()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        Assert.True((await Servicio(db).EntregarAsync(Entrega(envio), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();
        // Como los entregados antes del despliegue: en ENTREGADO_TECNOLOGIA, sin token ni código.
        var anterior = await db.TrasladosTramite.SingleAsync();
        anterior.TokenEntrega = null;
        anterior.CodigoEntrega = null;
        anterior.FechaCodigoEntrega = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var reloj = new RelojDePrueba(Inicio);

        var r = await Servicio(db, reloj: reloj).RenovarEntregaPorEnvioAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(Guid.Empty, r.Value!.Token);
        Assert.Matches("^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{6}$", r.Value.Codigo);
        Assert.Equal(Inicio.AddMinutes(VigenciaCodigo.MinutosPorOmision), r.Value.VenceEn);
        Assert.Equal([envio.NumeroEnvio], r.Value.NumerosEnvio);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.Equal(r.Value.Token, traslado.TokenEntrega);
        Assert.Equal(r.Value.Codigo, traslado.CodigoEntrega);
        Assert.Equal(Inicio, traslado.FechaCodigoEntrega);

        // Ya con token, pedirlo otra vez por envío devuelve el mismo mientras siga vigente.
        var otraVez = await Servicio(db, reloj: reloj).RenovarEntregaPorEnvioAsync(envio.EnvioId);
        Assert.True(otraVez.IsSuccess, otraVez.Error);
        Assert.Equal(r.Value.Token, otraVez.Value!.Token);
        Assert.Equal(r.Value.Codigo, otraVez.Value.Codigo);
    }

    [Fact]
    public async Task Pendientes_PorConfirmar_AgrupaPorToken()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var lote = new[] { await e.EnvioEnTransportacionAsync(2), await e.EnvioEnTransportacionAsync(1) };
        var solo = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), [.. lote, solo]);
        var reloj = new RelojDePrueba(Inicio);
        var primero = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(lote), Telefono);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(10));
        var segundo = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(solo), Telefono);
        db.ChangeTracker.Clear();

        var r = await Servicio(db, reloj: reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.PorConfirmar.Count);
        // El más antiguo primero: es el que más lleva esperando a Tecnología.
        var a = r.Value.PorConfirmar[0];
        Assert.Equal(primero.Value!.Token, a.Token);
        Assert.Equal(primero.Value.Codigo, a.Codigo);
        Assert.Equal(primero.Value.VenceEn, a.VenceEn);
        Assert.False(a.Vencido);
        Assert.Equal(lote.Select(x => x.EnvioId).Order(), a.Envios.Select(x => x.EnvioId).Order());
        Assert.All(a.Envios, x => Assert.Equal(Inicio, x.Desde));
        Assert.Equal(2, a.Envios.Single(x => x.EnvioId == lote[0].EnvioId).Equipos.Count);
        var b = r.Value.PorConfirmar[1];
        Assert.Equal(segundo.Value!.Token, b.Token);
        Assert.Equal(solo.EnvioId, Assert.Single(b.Envios).EnvioId);
        Assert.Equal(Inicio.AddMinutes(10), b.Envios[0].Desde);
    }

    [Fact]
    public async Task Pendientes_PorConfirmar_SoloDeQuienEntregoOElDueno()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        var entrega = await Servicio(db).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();

        var ana = await Servicio(db).ObtenerPendientesAsync();
        var luis = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).ObtenerPendientesAsync();
        var tercero = await Servicio(db, Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000aa"), "Rosa Tavárez").ObtenerPendientesAsync();

        Assert.Equal(entrega.Value!.Token, Assert.Single(ana.Value!.PorConfirmar).Token);
        Assert.Equal(entrega.Value.Token, Assert.Single(luis.Value!.PorConfirmar).Token);
        // Quien estuvo frente a soporte fue Ana, aunque el traslado sea de Luis.
        Assert.Equal(Ana, ana.Value.PorConfirmar[0].EntregadoPor);
        Assert.True(tercero.IsSuccess, tercero.Error);
        Assert.Empty(tercero.Value!.PorConfirmar);
    }

    /// <summary>Global (superadministrador) ve todos los lotes por confirmar, de cualquiera, y quién los entregó.</summary>
    [Fact]
    public async Task Pendientes_PorConfirmar_GlobalVeTodos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var deAna = await e.EnvioEnTransportacionAsync(1);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), deAna);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        var loteAna = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(deAna), Telefono);
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        var loteLuis = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj).EntregarAsync(Entrega(deLuis), Telefono);
        db.ChangeTracker.Clear();

        var global = await Servicio(db, SuperAdmin, "Super Admin", rol: RolGlobal, reloj: reloj).ObtenerPendientesAsync();
        var ana = await Servicio(db, reloj: reloj).ObtenerPendientesAsync();

        Assert.True(global.IsSuccess, global.Error);
        // Ve los lotes y quién los entregó, pero no su código: no es suyo (CodigoTramiteSuperadminTests).
        Assert.True(loteLuis.IsSuccess, loteLuis.Error);
        Assert.Equal([(deAna.NumeroEnvio, Ana), (deLuis.NumeroEnvio, Luis)],
            global.Value!.PorConfirmar.Select(x => (x.Envios[0].NumeroEnvio, x.EntregadoPor)));
        Assert.All(global.Value.PorConfirmar, x =>
        {
            Assert.Null(x.Token);
            Assert.Null(x.Codigo);
            Assert.True(x.TieneCodigo);
        });
        // Los demás de Trámite siguen viendo solo lo suyo.
        Assert.Equal(loteAna.Value!.Token, Assert.Single(ana.Value!.PorConfirmar).Token);
    }

    /// <summary>
    /// Global acota la pantalla a un usuario de Trámite: lo que lleva encima y sus lotes. Lo que
    /// espera en Transportación no es de nadie y sigue igual. Trámite no puede pedir a otro.
    /// </summary>
    [Fact]
    public async Task Pendientes_GlobalFiltraPorUsuario_TramiteNoPideAOtro()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var deAna = await e.EnvioEnTransportacionAsync(1);
        var encimaLuis = await e.EnvioEnTransportacionAsync(1);
        var entregadoLuis = await e.EnvioEnTransportacionAsync(1);
        var sinDueno = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), deAna);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), encimaLuis);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), entregadoLuis);
        Assert.True((await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj)
            .EntregarAsync(Entrega(entregadoLuis), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var global = Servicio(db, SuperAdmin, "Super Admin", rol: RolGlobal, reloj: reloj);
        var todos = await global.ObtenerPendientesAsync();
        var soloLuis = await global.ObtenerPendientesAsync(EscenarioCustodia.UsuarioOtroTramite);
        var anaPideLuis = await Servicio(db, reloj: reloj).ObtenerPendientesAsync(EscenarioCustodia.UsuarioOtroTramite);

        Assert.Equal(2, todos.Value!.DeCompaneros.Count);
        Assert.Equal(encimaLuis.EnvioId, Assert.Single(soloLuis.Value!.DeCompaneros).EnvioId);
        Assert.Equal(entregadoLuis.EnvioId, Assert.Single(soloLuis.Value.PorConfirmar).Envios[0].EnvioId);
        Assert.Contains(sinDueno.EnvioId, soloLuis.Value.PorRecoger.Select(x => x.EnvioId));
        Assert.Equal(ErrorType.Forbidden, anaPideLuis.ErrorType);
    }

    [Fact]
    public async Task Pendientes_PorConfirmar_SaleAlRecibirTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        Assert.True((await Servicio(db).EntregarAsync(Entrega(envio), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();
        Assert.Single((await Servicio(db).ObtenerPendientesAsync()).Value!.PorConfirmar);
        db.ChangeTracker.Clear();
        // Tecnología lo recibió: el envío sale de ENTREGADO_TECNOLOGIA y el traslado se cierra.
        var recibido = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recibido.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
        (await db.TrasladosTramite.SingleAsync()).Activo = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.PorConfirmar);
    }

    [Fact]
    public async Task Pendientes_PorConfirmar_SinTokenUnoPorEnvio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Servicio(db), envios);
        Assert.True((await Servicio(db).EntregarAsync(Entrega(envios), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();
        // Como los entregados antes del despliegue: en ENTREGADO_TECNOLOGIA, sin token ni código.
        foreach (var anterior in await db.TrasladosTramite.ToListAsync())
        {
            anterior.TokenEntrega = null;
            anterior.CodigoEntrega = null;
            anterior.FechaCodigoEntrega = null;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.PorConfirmar.Count);
        Assert.All(r.Value.PorConfirmar, x =>
        {
            Assert.Null(x.Token);
            Assert.Null(x.Codigo);
            Assert.Null(x.VenceEn);
            Assert.Single(x.Envios);
        });
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), r.Value.PorConfirmar.Select(x => x.Envios[0].EnvioId).Order());
    }

    [Fact]
    public async Task Pendientes_PorConfirmar_MarcaVencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        await ParametroMinutosAsync(db, 2 * 60);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envio), Telefono);
        db.ChangeTracker.Clear();

        reloj.Avanzar(TimeSpan.FromMinutes(119));
        var antes = await Servicio(db, reloj: reloj).ObtenerPendientesAsync();
        // En el instante exacto del vencimiento ya no vale (misma regla que la sede).
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        var despues = await Servicio(db, reloj: reloj).ObtenerPendientesAsync();

        Assert.False(Assert.Single(antes.Value!.PorConfirmar).Vencido);
        var lote = Assert.Single(despues.Value!.PorConfirmar);
        Assert.True(lote.Vencido);
        // Se sigue mostrando cuál era: renovarlo es decisión de quien lo abre.
        Assert.Equal(entrega.Value!.Token, lote.Token);
        Assert.Equal(Inicio.AddHours(2), lote.VenceEn);
    }

    [Fact]
    public async Task Pendientes_CambioDelParametro_NoMueveElCodigoYaGenerado_YElRenovadoUsaElDeHoy()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        await ParametroMinutosAsync(db, 2 * 60);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envio), Telefono);
        Assert.Equal(Inicio.AddHours(2), (await db.TrasladosTramite.AsNoTracking().SingleAsync()).VenceCodigoEntrega);
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia)).Valor = 30;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        reloj.Avanzar(TimeSpan.FromMinutes(90));
        var antes = Assert.Single((await Servicio(db, reloj: reloj).ObtenerPendientesAsync()).Value!.PorConfirmar);
        reloj.Avanzar(TimeSpan.FromMinutes(30));
        db.ChangeTracker.Clear();
        var renovado = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value!.Token, liberar: false);

        Assert.Equal((Inicio.AddHours(2), false), (antes.VenceEn, antes.Vencido));
        Assert.True(renovado.IsSuccess, renovado.Error);
        Assert.NotEqual(entrega.Value.Token, renovado.Value!.Token);
        // El nuevo nace con el valor de hoy (30 min) y lo guarda.
        Assert.Equal(reloj.Ahora.AddMinutes(30), renovado.Value.VenceEn);
        db.ChangeTracker.Clear();
        Assert.Equal(reloj.Ahora.AddMinutes(30), (await db.TrasladosTramite.SingleAsync()).VenceCodigoEntrega);
    }

    [Fact]
    public async Task Pendientes_FilaSinVencimientoGuardado_UsaElParametroVigente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        await ParametroMinutosAsync(db, 2 * 60);
        var reloj = new RelojDePrueba(Inicio);
        Assert.True((await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envio), Telefono)).IsSuccess);
        (await db.TrasladosTramite.SingleAsync()).VenceCodigoEntrega = null;
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia)).Valor = 45;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var lote = Assert.Single((await Servicio(db, reloj: reloj).ObtenerPendientesAsync()).Value!.PorConfirmar);

        Assert.Equal(Inicio.AddMinutes(45), lote.VenceEn);
    }

    [Fact]
    public async Task Pendientes_LlevoEncima_YaNoIncluyeLoEntregado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregado = await e.EnvioEnTransportacionAsync(1);
        var encima = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), entregado, encima);
        Assert.True((await Servicio(db).EntregarAsync(Entrega(entregado), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();
        var luis = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(encima.EnvioId, Assert.Single(r.Value!.LlevoEncima).EnvioId);
        Assert.Equal(entregado.EnvioId, Assert.Single(Assert.Single(r.Value.PorConfirmar).Envios).EnvioId);
        // Lo entregado tampoco aparece como "de compañeros" para los demás.
        Assert.Equal(encima.EnvioId, Assert.Single(luis.Value!.DeCompaneros).EnvioId);
    }

    private static async Task ParametroMinutosAsync(SistemaEnviosDbContext db, int minutos)
    {
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, Valor = minutos, Unidad = "minutos",
            Minimo = 5, Maximo = 10080, Descripcion = "Minutos que sirve el código."
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static EntregarTramiteRequest Entrega(params Envio[] envios) => new() { EnvioIds = [.. envios.Select(x => x.EnvioId)] };

    private static async Task RecogerAsync(SistemaEnviosDbContext db, TramiteService servicio, params Envio[] envios)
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
        var r = await servicio.RecogerAsync(new RecogerRequest { Envios = lista }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static TramiteService Servicio(
        SistemaEnviosDbContext db, Guid? usuario = null, string nombre = Ana, string rol = RolTramite, TimeProvider? reloj = null)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(usuario ?? EscenarioCustodia.UsuarioTramite, nombre, [rol]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }
}
