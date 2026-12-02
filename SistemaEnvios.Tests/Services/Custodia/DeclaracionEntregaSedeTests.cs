using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// "Entregué en la sede" ya no recibe: deja los envíos por confirmar con un token y un código
/// corto por lote, y el chofer sigue respondiendo hasta que Transportación confirme.
/// </summary>
public sealed class DeclaracionEntregaSedeTests
{
    private const string Alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);
    private static readonly DateTime Inicio = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Entregar_QuedaPendienteDeTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var historial = await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId)
            .OrderByDescending(x => x.HistorialEstadoEnvioId).FirstAsync();
        Assert.Equal("El chofer Ramón Castillo lo entregó en Transportación; falta que Transportación lo confirme.",
            historial.Observaciones);
    }

    [Fact]
    public async Task Entregar_AsignacionSigueActivaConFechaEntregaDestino()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var reloj = new RelojDePrueba(Inicio);

        await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envio), Flota);

        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.True(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, asignacion.Resultado);
        Assert.Equal(Inicio, asignacion.FechaEntregaDestino);
        Assert.Null(asignacion.FechaFin);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino);
        Assert.Equal(18.4861m, evento.Latitud);
        Assert.Equal(-69.9312m, evento.Longitud);
        Assert.Equal(asignacion.AsignacionChoferId, evento.AsignacionChoferId);
        Assert.Equal("Entregado en Transportación (sede), por confirmar.", evento.Observaciones);
    }

    [Fact]
    public async Task Entregar_LoteCompartiTokenYCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await CambioDeChoferEnRutaTests.EnCaminoAsync(e), await CambioDeChoferEnRutaTests.EnCaminoAsync(e) };
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 6 * 60);

        var r = await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envios), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var asignaciones = await db.AsignacionesChofer.ToListAsync();
        Assert.All(asignaciones, x => Assert.Equal(r.Value!.Token, x.TokenEntregaSede));
        Assert.All(asignaciones, x => Assert.Equal(r.Value!.Codigo, x.CodigoEntregaSede));
        Assert.NotEqual(Guid.Empty, r.Value!.Token);
        Assert.Equal(2, r.Value.Entregados);
        Assert.Equal(envios.Select(x => x.NumeroEnvio).Order(), r.Value.NumerosEnvio.Order());
        Assert.Equal(Inicio.AddHours(6), r.Value.VenceEn);
    }

    [Fact]
    public async Task Entregar_CodigoSeisCaracteresDelAlfabeto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(6, r.Value!.Codigo.Length);
        Assert.All(r.Value.Codigo, c => Assert.Contains(c, Alfabeto));
        // Y el generador, por sí solo, tampoco usa nada fuera del alfabeto.
        for (var i = 0; i < 200; i++)
            Assert.Matches("^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{6}$", CodigoEntregaSede.Nuevo());
    }

    [Fact]
    public async Task Entregar_NoAvisaATramite()
    {
        // Trámite solo recoge lo que Transportación ya confirmó: el aviso sale al confirmar (Fase 3).
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite));
    }

    [Fact]
    public async Task Entregar_DosLotes_CodigosDistintos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var primero = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var segundo = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        var a = await Servicio(db).EntregarEnTransportacionAsync(Lote(primero), Flota);
        var b = await Servicio(db).EntregarEnTransportacionAsync(Lote(segundo), Flota);

        Assert.True(a.IsSuccess, a.Error);
        Assert.True(b.IsSuccess, b.Error);
        Assert.NotEqual(a.Value!.Token, b.Value!.Token);
        Assert.NotEqual(a.Value.Codigo, b.Value.Codigo);
    }

    [Fact]
    public async Task CodigoUnico_ChocaConUnaAsignacionActiva_GeneraOtro()
    {
        // El código solo tiene que ser único entre los lotes vivos: con uno activo que ya lo usa, el
        // generador sigue probando hasta dar con uno libre.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var ocupada = await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == envio.EnvioId);
        ocupada.CodigoEntregaSede = "AAAAAA";
        await db.SaveChangesAsync();
        var candidatos = new Queue<string>(["AAAAAA", "AAAAAA", "BBBBBB"]);

        var codigo = await CodigoEntregaSede.NuevoUnicoAsync(db, default, candidatos.Dequeue);

        Assert.Equal("BBBBBB", codigo);
    }

    [Fact]
    public async Task MisEnvios_PendienteSede_TraeTokenYCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregado = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var enCamino = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 6 * 60);
        var r = (await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(entregado), Flota)).Value!;

        var lista = (await Servicio(db, reloj).ListarMisEnviosAsync()).Value!;

        // Siguen en su lista: responde por ellos hasta que Transportación confirme.
        var items = lista.Grupos.SelectMany(x => x.Envios).ToList();
        var pendiente = items.Single(x => x.EnvioId == entregado.EnvioId);
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, pendiente.EstadoCodigo);
        Assert.Equal(r.Token, pendiente.TokenEntregaSede);
        Assert.Equal(r.Codigo, pendiente.CodigoEntregaSede);
        Assert.Equal(Inicio.AddHours(6), pendiente.VenceEntregaSede);
        var otro = items.Single(x => x.EnvioId == enCamino.EnvioId);
        Assert.Null(otro.TokenEntregaSede);
        Assert.Null(otro.CodigoEntregaSede);
        Assert.Null(otro.VenceEntregaSede);
    }

    [Fact]
    public async Task Renovar_TokenVencido_GeneraOtro()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await CambioDeChoferEnRutaTests.EnCaminoAsync(e), await CambioDeChoferEnRutaTests.EnCaminoAsync(e) };
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var original = (await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envios), Flota)).Value!;
        reloj.Avanzar(TimeSpan.FromHours(3));

        var r = await Servicio(db, reloj).RenovarEntregaSedeAsync(original.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(original.Token, r.Value!.Token);
        Assert.Equal(6, r.Value.Codigo.Length);
        Assert.Equal(reloj.Ahora.AddHours(2), r.Value.VenceEn);
        Assert.Equal(2, r.Value.Entregados);
        db.ChangeTracker.Clear();
        var asignaciones = await db.AsignacionesChofer.ToListAsync();
        Assert.All(asignaciones, x => Assert.Equal(r.Value.Token, x.TokenEntregaSede));
        Assert.All(asignaciones, x => Assert.Equal(r.Value.Codigo, x.CodigoEntregaSede));
        Assert.All(asignaciones, x => Assert.True(x.Activa));
        // El QR viejo ya no sirve.
        Assert.Equal(ErrorType.NotFound, (await Servicio(db, reloj).RenovarEntregaSedeAsync(original.Token, liberar: false)).ErrorType);
    }

    [Fact]
    public async Task Renovar_NoCambiaFechaEntregaDestino()
    {
        // Cuándo lo dejó en la sede no cambia por renovar el QR: lo que vuelve a empezar es la
        // vigencia del código (FechaCodigoEntregaSede).
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var original = (await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envio), Flota)).Value!;
        db.ChangeTracker.Clear();
        var declarada = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(Inicio, declarada.FechaEntregaDestino);
        Assert.Equal(Inicio, declarada.FechaCodigoEntregaSede);
        reloj.Avanzar(TimeSpan.FromHours(3));
        var renovado = reloj.Ahora;

        var r = await Servicio(db, reloj).RenovarEntregaSedeAsync(original.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(renovado.AddHours(2), r.Value!.VenceEn);
        db.ChangeTracker.Clear();
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(Inicio, asignacion.FechaEntregaDestino);
        Assert.Equal(renovado, asignacion.FechaCodigoEntregaSede);
        // El código nuevo vale: renovarlo otra vez enseguida devuelve el mismo.
        reloj.Avanzar(TimeSpan.FromMinutes(10));
        var otraVez = (await Servicio(db, reloj).RenovarEntregaSedeAsync(r.Value.Token, liberar: false)).Value!;
        Assert.Equal(r.Value.Token, otraVez.Token);
        Assert.Equal(r.Value.VenceEn, otraVez.VenceEn);
        // Y la lista del chofer muestra el vencimiento del código nuevo.
        var item = (await Servicio(db, reloj).ListarMisEnviosAsync()).Value!.Grupos.SelectMany(x => x.Envios).Single();
        Assert.Equal(renovado.AddHours(2), item.VenceEntregaSede);
    }

    [Fact]
    public async Task Renovar_TokenVigente_DevuelveElMismo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var original = (await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envio), Flota)).Value!;
        reloj.Avanzar(TimeSpan.FromMinutes(30));

        var r = await Servicio(db, reloj).RenovarEntregaSedeAsync(original.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(original.Token, r.Value!.Token);
        Assert.Equal(original.Codigo, r.Value.Codigo);
        Assert.Equal(original.VenceEn, r.Value.VenceEn);
    }

    [Fact]
    public async Task Renovar_TokenAjeno_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var reloj = new RelojDePrueba(Inicio);
        var original = (await Servicio(db, reloj).EntregarEnTransportacionAsync(Lote(envio), Flota)).Value!;
        reloj.Avanzar(TimeSpan.FromDays(3));

        var r = await Servicio(db, reloj, CambioDeChoferEnRutaTests.ChoferJose()).RenovarEntregaSedeAsync(original.Token, liberar: false);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        // Nada del envío ajeno en el mensaje, y el lote queda como estaba.
        Assert.DoesNotContain(envio.NumeroEnvio, r.Error);
        Assert.Null(r.Value);
        db.ChangeTracker.Clear();
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(original.Token, asignacion.TokenEntregaSede);
        Assert.Equal(original.Codigo, asignacion.CodigoEntregaSede);
    }

    [Fact]
    public async Task Renovar_TokenInexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).RenovarEntregaSedeAsync(Guid.NewGuid(), liberar: false);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    [Fact]
    public async Task Entregar_SegundaVez_YaNoEstaEnTransito()
    {
        // Doble toque o reintento por mala señal: el segundo falla y no cambia el token del lote.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        var primero = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        var segundo = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        Assert.Equal(ErrorType.Conflict, segundo.ErrorType);
        Assert.Contains("ya no está en tránsito", segundo.Error);
        db.ChangeTracker.Clear();
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(primero.Value!.Token, asignacion.TokenEntregaSede);
        Assert.Equal(primero.Value.Codigo, asignacion.CodigoEntregaSede);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino).ToListAsync());
    }

    private static async Task ParametroMinutosAsync(SistemaEnviosDbContext db, int minutos)
    {
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.MinVencimientoCodigoSede, Valor = minutos, Unidad = "minutos",
            Minimo = 5, Maximo = 10080, Descripcion = "Minutos que sirve el código del chofer en la sede."
        });
        await db.SaveChangesAsync();
    }

    private static EntregaLoteRequest Lote(params Envio[] envios) => new() { EnvioIds = [.. envios.Select(x => x.EnvioId)] };

    private static ChoferService Servicio(SistemaEnviosDbContext db, TimeProvider? reloj = null, IUserContext? usuario = null) =>
        new(db, new UnitOfWork(db), usuario ?? CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(db),
            new RegistroCustodia(db), reloj ?? TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
