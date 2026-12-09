using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// El procesador avisa a Trámite y Archivo cuando un envío lleva demasiado tiempo en Transportación
/// sin que lo recoja, o cuando lo recogió y no llega a Tecnología. Una sola alerta por envío y por
/// entrada al estado; el aviso va solo a Trámite (el superadministrador lo ve sin otra fila).
/// </summary>
public sealed class AlertasTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string Ana = "Ana Mercedes Peña";
    private static readonly DateTime Inicio = new(2026, 11, 27, 16, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task SinRecoger_PasadoElTiempo_Alerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-4));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, r.AlertasSinRecoger);
        Assert.True(r.HuboActividad);
        var evento = await e.Db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaSinRecoger);
        Assert.Equal((envio.EnvioId, (Guid?)null, reloj.Ahora), (evento.EnvioId, evento.UsuarioId, evento.Fecha));
        // Una sola notificación, a Trámite: Transportación no la recibe.
        var aviso = await e.Db.Notificaciones.SingleAsync();
        Assert.Equal(AvisosDeCustodia.TipoSinRecoger, aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.DestinoTramite, aviso.DestinatarioRol);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal("Envío sin recoger", aviso.Titulo);
        Assert.Equal($"El envío {envio.NumeroEnvio} lleva más de 4 h en Transportación sin que Trámite y Archivo lo recoja.", aviso.Mensaje);
        // Avisar no cambia el estado.
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task SinRecoger_AntesDelTiempo_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-4).AddMinutes(1));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasSinRecoger);
        Assert.Empty(await e.Db.EventosCustodia.ToListAsync());
        Assert.Empty(await e.Db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task SinRecoger_NoRepiteEnSiguienteCiclo()
    {
        var (e, reloj) = await EscenarioAsync();
        await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-5));

        var primera = await Procesador(e.Db, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segunda = await Procesador(e.Db, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromHours(10));
        var tercera = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0, 0), (primera.AlertasSinRecoger, segunda.AlertasSinRecoger, tercera.AlertasSinRecoger));
        Assert.False(segunda.HuboActividad);
        Assert.Single(e.Db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaSinRecoger));
        Assert.Single(e.Db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger));
    }

    [Fact]
    public async Task SinRecoger_NuevaEntrada_VuelveAAlertar()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-5));
        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);

        // Corrección manual: el envío vuelve a entrar en RECIBIDO_TRANSPORTACION después de la alerta.
        reloj.Avanzar(TimeSpan.FromHours(1));
        await EntradaAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTransportacion, reloj.Ahora);
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);

        reloj.Avanzar(TimeSpan.FromHours(4));
        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);

        Assert.Equal(2, await e.Db.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.AlertaSinRecoger));
    }

    [Fact]
    public async Task SinRecoger_UsaParametroVigente()
    {
        var (e, reloj) = await EscenarioAsync();
        await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-2));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);

        e.Db.ChangeTracker.Clear();
        (await e.Db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.HorasAlertaRecogidaTramite)).Valor = 1;
        await e.Db.SaveChangesAsync();

        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSinRecoger);
        var aviso = await e.Db.Notificaciones.SingleAsync();
        Assert.Contains("lleva más de 1 h en Transportación", aviso.Mensaje);
    }

    [Fact]
    public async Task SinRecoger_PrivadoOConRecepcion_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var hace = reloj.Ahora.AddHours(-10);
        var privado = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, privado: true);
        await EntradaAsync(e, privado, EstadoEnvioCodigos.RecibidoPorTransportacion, hace);
        var conRecepcion = await EnTransportacionDesdeAsync(e, hace);
        e.Db.Recepciones.Add(new Recepcion
        {
            EnvioId = conRecepcion.EnvioId,
            EstadoRecepcion = default,
            UsuarioQueAsignoId = Guid.NewGuid(),
            FechaCreacion = hace
        });
        // Y uno hacia la filial: no es del tramo de Trámite.
        var vuelta = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, DireccionEnvioEnum.HaciaFilial);
        await EntradaAsync(e, vuelta, EstadoEnvioCodigos.RecibidoPorTransportacion, hace);

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasSinRecoger);
        Assert.Empty(await e.Db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task SinRecoger_RecogidoConTodosFaltantes_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var vacio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-6), equipos: 2);
        var equipos = await EquiposAsync(e.Db, vacio);
        var recogida = await Tramite(e.Db, new RelojDePrueba(reloj.Ahora.AddHours(-5))).RecogerAsync(new RecogerRequest
        {
            Envios = [new RecogerEnvioRequest
            {
                EnvioId = vacio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No está" })]
            }]
        }, Telefono);
        Assert.True(recogida.IsSuccess, recogida.Error);
        // Aunque falten todos, Trámite lo recogió: ya no espera en Transportación.
        Assert.Equal([vacio.NumeroEnvio], recogida.Value!.Recogidos);

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasSinRecoger);
        Assert.False(await e.Db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger));
    }

    [Fact]
    public async Task TrasladoDemorado_PasadoElTiempo_Alerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-3));
        await RecogerTodoAsync(e, envio, reloj.Ahora.AddHours(-2).AddMinutes(1));

        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasTrasladoDemorado);
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        var r = await Procesador(e.Db, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromHours(3));
        var despues = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0, 0), (r.AlertasTrasladoDemorado, r.AlertasSinRecoger, despues.AlertasTrasladoDemorado));
        Assert.True(r.HuboActividad);
        var evento = await e.Db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaTrasladoDemorado);
        Assert.Equal((envio.EnvioId, (Guid?)null), (evento.EnvioId, evento.UsuarioId));
        var aviso = await e.Db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoTrasladoDemorado);
        Assert.Equal(AvisosDeCustodia.DestinoTramite, aviso.DestinatarioRol);
        Assert.Equal("Traslado demorado", aviso.Titulo);
        Assert.Equal($"El envío {envio.NumeroEnvio} lo recogió {Ana} hace más de 2 h y no ha llegado a Tecnología.", aviso.Mensaje);
        Assert.False(await e.Db.Notificaciones.AnyAsync(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTransportacion));

        // Pendiente mientras siga en manos de Trámite; se cierra al entregar en Tecnología.
        Assert.True(Assert.Single((await Campana(e.Db, Global())).Items, x => x.Tipo == AvisosDeCustodia.TipoTrasladoDemorado).Pendiente);
        var entrega = await Tramite(e.Db, reloj).EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.True(entrega.IsSuccess, entrega.Error);
        var cerrado = (await Campana(e.Db, Global(), new() { IncluirResueltas = true })).Items
            .Single(x => x.Tipo == AvisosDeCustodia.TipoTrasladoDemorado);
        Assert.False(cerrado.Pendiente);
    }

    [Fact]
    public async Task TrasladoDemorado_YaEntregado_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-6));
        await RecogerTodoAsync(e, envio, reloj.Ahora.AddHours(-5));
        var entrega = await Tramite(e.Db, new RelojDePrueba(reloj.Ahora.AddHours(-4)))
            .EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.True(entrega.IsSuccess, entrega.Error);

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((0, 0), (r.AlertasTrasladoDemorado, r.AlertasSinRecoger));
        Assert.False(await e.Db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.AlertaTrasladoDemorado));
    }

    [Fact]
    public async Task Alertas_ErrorEnUnEnvio_SigueConLosDemas()
    {
        var interceptor = new FallaAlGuardarElEnvio();
        await using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(interceptor)
            .Options);
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var falla = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-6));
        var bien = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-6));
        var enManos = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-6));
        await RecogerTodoAsync(e, enManos, reloj.Ahora.AddHours(-5));
        interceptor.EnvioId = falla.EnvioId;

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((1, 1, 1), (r.Errores, r.AlertasSinRecoger, r.AlertasTrasladoDemorado));
        db.ChangeTracker.Clear();
        Assert.Equal([bien.EnvioId, enManos.EnvioId],
            await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaSinRecoger || x.Tipo == TiposEventoCustodia.AlertaTrasladoDemorado)
                .OrderBy(x => x.EnvioId).Select(x => x.EnvioId).ToListAsync());
        Assert.False(await db.Notificaciones.AnyAsync(x => x.EnvioId == falla.EnvioId));

        // Al siguiente ciclo, ya sin el problema, el que falló sí alerta (y solo ese).
        interceptor.EnvioId = null;
        var siguiente = await Procesador(db, reloj).RevisarAsync(default);
        Assert.Equal((0, 1, 0), (siguiente.Errores, siguiente.AlertasSinRecoger, siguiente.AlertasTrasladoDemorado));
    }

    [Fact]
    public async Task AvisoSinRecoger_SeCierraAlRecoger()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EnTransportacionDesdeAsync(e, reloj.Ahora.AddHours(-5));
        await Procesador(e.Db, reloj).RevisarAsync(default);

        var abierto = Assert.Single((await Campana(e.Db, UsuarioTramite(e.Db))).Items);
        Assert.Equal(AvisosDeCustodia.TipoSinRecoger, abierto.Tipo);
        Assert.True(abierto.Pendiente);
        // El superadministrador lo ve sin otra fila.
        Assert.True(Assert.Single((await Campana(e.Db, Global())).Items).Pendiente);

        await RecogerTodoAsync(e, envio, reloj.Ahora);

        Assert.DoesNotContain((await Campana(e.Db, UsuarioTramite(e.Db))).Items, x => x.Tipo == AvisosDeCustodia.TipoSinRecoger);
        var global = await Campana(e.Db, Global(), new() { IncluirResueltas = true });
        Assert.False(Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoSinRecoger).Pendiente);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(EscenarioCustodia, RelojDePrueba)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        return (e, new RelojDePrueba(Inicio));
    }

    /// <summary>Envío interno hacia Tecnología que entró en RECIBIDO_TRANSPORTACION en <paramref name="desde"/>.</summary>
    internal static async Task<Envio> EnTransportacionDesdeAsync(EscenarioCustodia e, DateTime desde, int equipos = 2)
    {
        var envio = await e.EnvioEnTransportacionAsync(equipos);
        await EntradaAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTransportacion, desde);
        return envio;
    }

    /// <summary>El registro de entrada al estado (lo que deja la máquina de estados), sin tocar el envío.</summary>
    private static async Task EntradaAsync(EscenarioCustodia e, Envio envio, string estado, DateTime fecha)
    {
        e.Db.ChangeTracker.Clear();
        var recargado = await e.Db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[estado].EstadoEnvioId;
        e.Db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId,
            EstadoEnvioId = e.Estados[estado].EstadoEnvioId,
            UbicacionId = e.Tecnologia.UbicacionId,
            UsuarioId = EscenarioCustodia.UsuarioChofer,
            Fecha = fecha,
            FechaCreacion = fecha
        });
        await e.Db.SaveChangesAsync();
        e.Db.ChangeTracker.Clear();
    }

    private static async Task RecogerTodoAsync(EscenarioCustodia e, Envio envio, DateTime cuando)
    {
        var equipos = await EquiposAsync(e.Db, envio);
        var r = await Tramite(e.Db, new RelojDePrueba(cuando)).RecogerAsync(new RecogerRequest
        {
            Envios = [new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            }]
        }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        e.Db.ChangeTracker.Clear();
    }

    private static async Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private static ProcesadorAlertasCustodia Procesador(SistemaEnviosDbContext db, TimeProvider reloj) =>
        ProcesadorAlertasCustodiaTests.Procesador(db, reloj);

    private static void PerfilTramite(SistemaEnviosDbContext db)
    {
        if (db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite)) return;
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
        db.SaveChanges();
    }

    private static TramiteService Tramite(SistemaEnviosDbContext db, TimeProvider reloj)
    {
        PerfilTramite(db);
        db.ChangeTracker.Clear();
        var contexto = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, Ana, [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    private static IUserContext UsuarioTramite(SistemaEnviosDbContext db)
    {
        PerfilTramite(db);
        return FakeUserContext.ConRoles(EscenarioCustodia.UsuarioTramite, "Auxiliar de Archivo", EscenarioCustodia.FilialExternaId, RolTramite);
    }

    private static IUserContext Global() => FakeUserContext.Global(Guid.NewGuid());

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(
        SistemaEnviosDbContext db, IUserContext u, ConsultarMisNotificacionesRequest? filtro = null)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(filtro ?? new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    /// <summary>Falla el guardado de lo que toque al envío indicado, como un error de base con ese envío.</summary>
    private sealed class FallaAlGuardarElEnvio : SaveChangesInterceptor
    {
        public int? EnvioId { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (EnvioId is int id && eventData.Context!.ChangeTracker.Entries<EventoCustodia>()
                    .Any(x => x.State == EntityState.Added && x.Entity.EnvioId == id))
                throw new InvalidOperationException("La base rechazó el guardado.");
            return ValueTask.FromResult(result);
        }
    }
}
