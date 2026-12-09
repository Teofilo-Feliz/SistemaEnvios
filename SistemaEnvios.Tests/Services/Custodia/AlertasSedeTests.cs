using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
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
/// El chofer pulsó "Entregué en la sede" y Transportación no lo confirma: pasados
/// MIN_ALERTA_CONFIRMACION_SEDE minutos desde la entrega, una alerta (una sola por asignación) y un
/// aviso a Transportación que se cierra al confirmar. El aviso de equipos con problema al recibir del
/// chofer sigue abierto hasta que Tecnología termina de recibir.
/// </summary>
public sealed class AlertasSedeTests
{
    private const string Ramon = "Ramón Castillo";
    private static readonly DateTime Inicio = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);
    private static readonly DatosDispositivo Oficina = new("10.0.0.7", "Firefox", null, null);

    [Fact]
    public async Task SedeSinConfirmar_PasadoElTiempo_Alerta()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-30));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, r.AlertasSedeSinConfirmar);
        Assert.True(r.HuboActividad);
        var a = await e.Db.AsignacionesChofer.SingleAsync();
        Assert.Equal(reloj.Ahora, a.FechaAlertaRecepcion);
        // La entrega del chofer no se toca: sigue siendo cuándo la declaró.
        Assert.Equal(reloj.Ahora.AddMinutes(-30), a.FechaEntregaDestino);
        var evento = await e.Db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaSedeSinConfirmar);
        Assert.Equal((envio.EnvioId, (Guid?)null, reloj.Ahora, (int?)a.AsignacionChoferId, (int?)e.Chofer.ChoferInternoId),
            (evento.EnvioId, evento.UsuarioId, evento.Fecha, evento.AsignacionChoferId, evento.ChoferInternoId));
        // Un solo aviso, a Transportación: Global lo ve sin otra fila.
        var aviso = await e.Db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar);
        Assert.Equal("SEDE_SIN_CONFIRMAR", aviso.Tipo);
        Assert.Equal((AvisosDeCustodia.DestinoTransportacion, envio.EnvioId, reloj.Ahora), (aviso.DestinatarioRol, aviso.EnvioId, aviso.FechaCreacion));
        Assert.Equal("Entrega del chofer sin confirmar", aviso.Titulo);
        Assert.Equal($"El chofer {Ramon} entregó el envío {envio.NumeroEnvio} en la sede hace más de 30 min y Transportación no lo ha confirmado.",
            aviso.Mensaje);
        Assert.Equal(1, await e.Db.Notificaciones.CountAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
        // Avisar no cambia el estado.
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task SedeSinConfirmar_AntesDelTiempo_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-29));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasSedeSinConfirmar);
        Assert.False(r.HuboActividad);
        Assert.Null((await e.Db.AsignacionesChofer.SingleAsync()).FechaAlertaRecepcion);
        Assert.False(await e.Db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.AlertaSedeSinConfirmar));
        Assert.False(await e.Db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
    }

    [Fact]
    public async Task SedeSinConfirmar_NoRepite()
    {
        var (e, reloj) = await EscenarioAsync();
        await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-45));

        var primera = await Procesador(e.Db, reloj).RevisarAsync(default);
        var cuando = reloj.Ahora;
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segunda = await Procesador(e.Db, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromHours(5));
        var tercera = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0, 0), (primera.AlertasSedeSinConfirmar, segunda.AlertasSedeSinConfirmar, tercera.AlertasSedeSinConfirmar));
        Assert.False(segunda.HuboActividad);
        Assert.Equal(cuando, (await e.Db.AsignacionesChofer.SingleAsync()).FechaAlertaRecepcion);
        Assert.Single(e.Db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaSedeSinConfirmar));
        Assert.Single(e.Db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
    }

    [Fact]
    public async Task SedeSinConfirmar_UsaParametroVigente()
    {
        var (e, reloj) = await EscenarioAsync();
        await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-10));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSedeSinConfirmar);

        e.Db.ChangeTracker.Clear();
        (await e.Db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaConfirmacionSede)).Valor = 5;
        await e.Db.SaveChangesAsync();

        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSedeSinConfirmar);
        var aviso = await e.Db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar);
        Assert.Contains("en la sede hace más de 5 min", aviso.Mensaje);
    }

    [Fact]
    public async Task SedeSinConfirmar_SinParametro_Usa30Minutos()
    {
        var (e, reloj) = await EscenarioAsync(conParametro: false);
        await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-29));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSedeSinConfirmar);

        reloj.Avanzar(TimeSpan.FromMinutes(1));
        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0), (r.AlertasSedeSinConfirmar, r.Errores));
        Assert.Contains("hace más de 30 min", (await e.Db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar)).Mensaje);
    }

    [Fact]
    public async Task SedeSinConfirmar_AvisoSeCierraAlConfirmar()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-40));
        await Procesador(e.Db, reloj).RevisarAsync(default);

        var abierto = Assert.Single((await Campana(e.Db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar);
        Assert.True(abierto.Pendiente);
        Assert.True(Assert.Single((await Campana(e.Db, Global())).Items, x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar).Pendiente);

        e.Db.ChangeTracker.Clear();
        var r = await RecepcionSedeConfirmarTests.Servicio(e.Db, reloj)
            .RecibirAsync(await RecepcionSedeConfirmarTests.TodoRecibidoAsync(e.Db, ViaRecepcionSedeEnum.Bandeja, [envio]), Oficina);
        Assert.True(r.IsSuccess, r.Error);

        Assert.DoesNotContain((await Campana(e.Db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar);
        var global = await Campana(e.Db, Global(), new() { IncluirResueltas = true });
        Assert.False(Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar).Pendiente);
        // Ya confirmado, la revisión no vuelve a alertar.
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasSedeSinConfirmar);
    }

    [Fact]
    public async Task PorRecibir_AlEntregarElChofer_AvisaATransportacionHastaQueConfirma()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EntregadoEnSedeAsync(e, reloj.Ahora);

        // Al momento, sin esperar la alerta: un aviso a Transportación por envío.
        var aviso = await e.Db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoPorRecibirEnSede);
        Assert.Equal("SEDE_POR_RECIBIR", aviso.Tipo);
        Assert.Equal((AvisosDeCustodia.DestinoTransportacion, envio.EnvioId, reloj.Ahora), (aviso.DestinatarioRol, aviso.EnvioId, aviso.FechaCreacion));
        Assert.Equal("Entrega del chofer por recibir", aviso.Titulo);
        Assert.Equal($"El chofer {Ramon} entregó el envío {envio.NumeroEnvio} en la sede. Transportación debe revisar los equipos y recibirlos con el código del chofer.",
            aviso.Mensaje);
        Assert.False(await e.Db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
        Assert.True(Assert.Single((await Campana(e.Db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoPorRecibirEnSede).Pendiente);

        e.Db.ChangeTracker.Clear();
        var r = await RecepcionSedeConfirmarTests.Servicio(e.Db, reloj)
            .RecibirAsync(await RecepcionSedeConfirmarTests.TodoRecibidoAsync(e.Db, ViaRecepcionSedeEnum.Bandeja, [envio]), Oficina);
        Assert.True(r.IsSuccess, r.Error);

        Assert.DoesNotContain((await Campana(e.Db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoPorRecibirEnSede);
    }

    [Fact]
    public async Task ProblemaEnRecepcion_PendienteHastaQueTecnologiaRecibe()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-5));
        var equipos = await e.Db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        e.Db.ChangeTracker.Clear();
        var r = await RecepcionSedeConfirmarTests.Servicio(e.Db, reloj).RecibirAsync(new RecibirEnSedeRequest
        {
            Via = ViaRecepcionSedeEnum.Bandeja,
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos =
                    [
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía." },
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                    ]
                }
            ]
        }, Oficina);
        Assert.True(r.IsSuccess, r.Error);

        // En Transportación y en manos de Trámite sigue abierto.
        Assert.True(await ProblemaPendienteAsync(e.Db));
        await PasarAAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        Assert.True(await ProblemaPendienteAsync(e.Db));
        await PasarAAsync(e, envio, EstadoEnvioCodigos.EntregadoATecnologia);
        Assert.True(await ProblemaPendienteAsync(e.Db));

        // Tecnología recibió (con o sin incidencia): se cierra.
        await PasarAAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTecnologia);
        Assert.False(await ProblemaPendienteAsync(e.Db));
        await PasarAAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);
        Assert.False(await ProblemaPendienteAsync(e.Db));
        Assert.DoesNotContain((await Campana(e.Db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionSede);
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
        await SembrarAsync(db, conParametro: true);
        var reloj = new RelojDePrueba(Inicio);
        var falla = await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-60));
        var bien = await EntregadoEnSedeAsync(e, reloj.Ahora.AddMinutes(-60));
        interceptor.EnvioId = falla.EnvioId;

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((1, 1), (r.Errores, r.AlertasSedeSinConfirmar));
        db.ChangeTracker.Clear();
        Assert.Equal([bien.EnvioId], await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaSedeSinConfirmar)
            .Select(x => x.EnvioId).ToListAsync());
        Assert.False(await db.Notificaciones.AnyAsync(x => x.EnvioId == falla.EnvioId && x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
        Assert.Null((await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == falla.EnvioId && x.Activa)).FechaAlertaRecepcion);

        // Al siguiente ciclo, ya sin el problema, el que falló sí alerta (y solo ese).
        interceptor.EnvioId = null;
        var siguiente = await Procesador(db, reloj).RevisarAsync(default);
        Assert.Equal((0, 1), (siguiente.Errores, siguiente.AlertasSedeSinConfirmar));
        Assert.Equal(2, await db.Notificaciones.CountAsync(x => x.Tipo == AvisosDeCustodia.TipoSedeSinConfirmar));
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(EscenarioCustodia, RelojDePrueba)> EscenarioAsync(bool conParametro = true)
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await SembrarAsync(db, conParametro);
        return (e, new RelojDePrueba(Inicio));
    }

    /// <summary>Los parámetros de custodia y, si se pide, MIN_ALERTA_CONFIRMACION_SEDE = 30.</summary>
    private static async Task SembrarAsync(SistemaEnviosDbContext db, bool conParametro)
    {
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        if (!conParametro) return;
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.MinAlertaConfirmacionSede, Valor = 30, Unidad = "minutos",
            Minimo = 5, Maximo = 120, Descripcion = ParametrosSistemaCodigos.MinAlertaConfirmacionSede
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Ramón pulsó "Entregué en la sede" en <paramref name="cuando"/>: el envío queda por confirmar.</summary>
    private static async Task<Envio> EntregadoEnSedeAsync(EscenarioCustodia e, DateTime cuando)
    {
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        e.Db.ChangeTracker.Clear();
        var r = await new ChoferService(e.Db, new UnitOfWork(e.Db), CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(e.Db),
                new RegistroCustodia(e.Db), new RelojDePrueba(cuando), new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);
        Assert.True(r.IsSuccess, r.Error);
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        e.Db.ChangeTracker.Clear();
        return envio;
    }

    /// <summary>Cambia el estado del envío sin pasar por un servicio: lo que importa es la regla del aviso.</summary>
    private static async Task PasarAAsync(EscenarioCustodia e, Envio envio, string estado)
    {
        e.Db.ChangeTracker.Clear();
        var recargado = await e.Db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[estado].EstadoEnvioId;
        await e.Db.SaveChangesAsync();
        e.Db.ChangeTracker.Clear();
    }

    private static async Task<bool> ProblemaPendienteAsync(SistemaEnviosDbContext db) =>
        Assert.Single((await Campana(db, Global(), new() { IncluirResueltas = true })).Items,
            x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionSede).Pendiente;

    private static ProcesadorAlertasCustodia Procesador(SistemaEnviosDbContext db, TimeProvider reloj) =>
        ProcesadorAlertasCustodiaTests.Procesador(db, reloj);

    private static IUserContext Global() => FakeUserContext.Global(Guid.NewGuid());

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(RecepcionSedeConfirmarTests.UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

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
                    .Any(x => x.State == EntityState.Added && x.Entity.EnvioId == id && x.Entity.Tipo == TiposEventoCustodia.AlertaSedeSinConfirmar))
                throw new InvalidOperationException("La base rechazó el guardado.");
            return ValueTask.FromResult(result);
        }
    }
}
