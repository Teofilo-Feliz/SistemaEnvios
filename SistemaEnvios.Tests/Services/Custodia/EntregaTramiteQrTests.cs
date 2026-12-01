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
    public async Task Entregar_VenceEnSegunHorasVencimientoQr()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        await ParametroHorasAsync(db, 6);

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
        Assert.Equal(Inicio.AddHours(VigenciaCodigoEntregaSede.HorasPorOmision), r.Value.VenceEn);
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
        await ParametroHorasAsync(db, 2);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envios), Telefono);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(90));

        var r = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value!.Token);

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
        await ParametroHorasAsync(db, 2);
        var reloj = new RelojDePrueba(Inicio);
        var entrega = await Servicio(db, reloj: reloj).EntregarAsync(Entrega(envios), Telefono);
        db.ChangeTracker.Clear();
        // En el instante exacto del vencimiento ya no vale.
        reloj.Avanzar(TimeSpan.FromHours(2));

        var r = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value!.Token);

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
        var viejo = await Servicio(db, reloj: reloj).RenovarEntregaAsync(entrega.Value.Token);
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

        var r = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RenovarEntregaAsync(entrega.Value!.Token);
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
        var dueno = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RenovarEntregaAsync(entrega.Value!.Token);
        var quienEntrego = await Servicio(db).RenovarEntregaAsync(entrega.Value.Token);

        Assert.True(dueno.IsSuccess, dueno.Error);
        Assert.Equal(entrega.Value.Token, dueno.Value!.Token);
        Assert.Equal(entrega.Value.Codigo, dueno.Value.Codigo);
        Assert.True(quienEntrego.IsSuccess, quienEntrego.Error);
        Assert.Equal(entrega.Value.Token, quienEntrego.Value!.Token);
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

        var r = await Servicio(db).RenovarEntregaAsync(entrega.Value!.Token);
        var porEnvio = await Servicio(db).RenovarEntregaPorEnvioAsync(envio.EnvioId);
        var inexistente = await Servicio(db).RenovarEntregaAsync(Guid.NewGuid());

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
        Assert.Equal(Inicio.AddHours(VigenciaCodigoEntregaSede.HorasPorOmision), r.Value.VenceEn);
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
        Assert.True(tercero.IsSuccess, tercero.Error);
        Assert.Empty(tercero.Value!.PorConfirmar);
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
        await ParametroHorasAsync(db, 2);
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

    private static async Task ParametroHorasAsync(SistemaEnviosDbContext db, int horas)
    {
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.HorasVencimientoQr, Valor = horas, Unidad = "horas",
            Minimo = 1, Maximo = 168, Descripcion = "Horas para que venza el QR."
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
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator());
    }
}
