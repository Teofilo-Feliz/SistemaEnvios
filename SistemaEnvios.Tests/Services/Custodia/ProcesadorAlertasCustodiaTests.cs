using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Ningún envío queda sin responsable: el sistema avisa cuando el chofer escaneó y no confirma,
/// devuelve el envío a quien lo entregó cuando nadie escaneó el QR, y avisa cuando la filial no
/// verifica lo que el chofer le dejó. Cada alerta sale una sola vez.
/// </summary>
public sealed class ProcesadorAlertasCustodiaTests
{
    private static readonly DateTime Inicio = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task EscaneoSinConfirmar_A14Min_NoAlerta()
    {
        var (e, reloj) = await EscenarioAsync();
        await PendienteAsync(e, escaneadoHace: TimeSpan.FromMinutes(14), reloj);

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasEscaneo);
        Assert.Null((await e.Db.AsignacionesChofer.SingleAsync()).FechaAlertaEscaneo);
    }

    [Fact]
    public async Task EscaneoSinConfirmar_A15Min_AlertaUnaVez()
    {
        var (e, reloj) = await EscenarioAsync();
        await PendienteAsync(e, escaneadoHace: TimeSpan.FromMinutes(15), reloj);

        var primera = await Procesador(e.Db, reloj).RevisarAsync(default);
        var cuando = reloj.Ahora;
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segunda = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, primera.AlertasEscaneo);
        Assert.Equal(0, segunda.AlertasEscaneo);
        var evento = await e.Db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaEscaneoSinConfirmar);
        Assert.Null(evento.UsuarioId);
        var a = await e.Db.AsignacionesChofer.SingleAsync();
        Assert.Equal(cuando, a.FechaAlertaEscaneo);
        // Avisar no cambia de manos el envío.
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, a.Resultado);
    }

    [Fact]
    public async Task QrSinEscanear_A23h59_NoVence()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.QrVencidos);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task QrSinEscanear_A24h_VenceYVuelveAEnFilial()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(24));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, r.QrVencidos);
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var a = await e.Db.AsignacionesChofer.SingleAsync();
        Assert.Equal((ResultadoAsignacionChoferEnum.Vencida, false, (DateTime?)Inicio), (a.Resultado, a.Activa, a.FechaFin));
        var historial = await e.Db.HistorialEstadosEnvio.OrderBy(x => x.HistorialEstadoEnvioId).LastAsync();
        Assert.Equal(UsuarioSistema.Id, historial.UsuarioId);
        Assert.Equal("QR vencido: el chofer no lo escaneó en 1 día.", historial.Observaciones);
        Assert.Single(e.Db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.QrVencido));
        // La entrega no ocurrió: el transporte vuelve a no tener fecha de entrega.
        Assert.Null((await e.Db.TransportesInternos.SingleAsync()).FechaEntregaTransportacion);
    }

    [Fact]
    public async Task QrSinEscanear_Vuelta_VuelveAEnTransportacion()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(25),
            origen: EstadoEnvioCodigos.EnTransportacion, direccion: DireccionEnvioEnum.HaciaFilial);

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, r.QrVencidos);
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task QrEscaneado_NoVence()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await PendienteAsync(e, escaneadoHace: TimeSpan.FromHours(29), reloj, entregadoHace: TimeSpan.FromHours(30));

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.QrVencidos);
        Assert.Equal(1, r.AlertasEscaneo);
        e.Db.ChangeTracker.Clear();
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await e.Db.AsignacionesChofer.SingleAsync()).Resultado);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Vencimiento_ConVenceQrGuardado_ElParametroNoLoMueve()
    {
        var (e, reloj) = await EscenarioAsync();
        await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(2));
        // Generado con 3 h: vale hasta entonces aunque el superadministrador baje el tiempo a 1 h.
        var a = await e.Db.AsignacionesChofer.SingleAsync();
        a.VenceQr = a.FechaEntrega.AddHours(3);
        (await e.Db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoQrChofer)).Valor = 60;
        await e.Db.SaveChangesAsync();

        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).QrVencidos);

        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).QrVencidos);
        e.Db.ChangeTracker.Clear();
        // El aviso dice lo que ese QR duró de verdad, no el parámetro de hoy.
        Assert.Equal("QR vencido: el chofer no lo escaneó en 3 h.", (await e.Db.AsignacionesChofer.SingleAsync()).Motivo);
    }

    [Fact]
    public async Task Vencimiento_VenceQrGuardadoMasCorto_VenceAunqueElParametroSeaMayor()
    {
        var (e, reloj) = await EscenarioAsync();
        await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromMinutes(30));
        var a = await e.Db.AsignacionesChofer.SingleAsync();
        a.VenceQr = a.FechaEntrega.AddMinutes(30);
        await e.Db.SaveChangesAsync();

        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).QrVencidos);
    }

    [Fact]
    public async Task Vencimiento_UsaElValorActualDelParametro()
    {
        var (e, reloj) = await EscenarioAsync();
        await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(2));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).QrVencidos);

        e.Db.ChangeTracker.Clear();
        (await e.Db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoQrChofer)).Valor = 60;
        await e.Db.SaveChangesAsync();

        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).QrVencidos);
    }

    [Fact]
    public async Task Vencimiento_CambioDeChoferEnRuta_ElEnvioSigueConElAnterior()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var transporte = await e.Db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var anterior = Asignacion(envio, transporte, e.Chofer, e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId,
            ResultadoAsignacionChoferEnum.Reemplazada, reloj.Ahora.AddHours(-30), activa: false);
        anterior.FechaPrimerEscaneo = anterior.FechaConfirmacion = anterior.FechaEntrega;
        anterior.FechaFin = reloj.Ahora.AddHours(-25);
        e.Db.AsignacionesChofer.Add(anterior);
        await e.Db.SaveChangesAsync();
        var nueva = Asignacion(envio, transporte, e.OtroChofer, e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion].EstadoEnvioId,
            ResultadoAsignacionChoferEnum.Pendiente, reloj.Ahora.AddHours(-25), activa: true);
        nueva.EntregadoPorChoferInternoId = e.Chofer.ChoferInternoId;
        e.Db.AsignacionesChofer.Add(nueva);
        await e.Db.SaveChangesAsync();

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal(1, r.QrVencidos);
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await e.Db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal((e.Chofer.ChoferInternoId, ResultadoAsignacionChoferEnum.Confirmada, (DateTime?)null),
            (activa.ChoferInternoId, activa.Resultado, activa.FechaFin));
        Assert.Equal(ResultadoAsignacionChoferEnum.Vencida,
            (await e.Db.AsignacionesChofer.SingleAsync(x => x.ChoferInternoId == e.OtroChofer.ChoferInternoId)).Resultado);
        // Un cambio de chofer en el camino no es asunto de la filial: el aviso es solo para Transportación.
        var avisos = await e.Db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoQrVencido).ToListAsync();
        Assert.Equal(AvisosDeCustodia.DestinoTransportacion, Assert.Single(avisos).DestinatarioRol);
    }

    [Fact]
    public async Task RecepcionPendiente_A4h_AlertaUnaVez()
    {
        var (e, reloj) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial);
        var transporte = await e.Db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var a = Asignacion(envio, transporte, e.Chofer, e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId,
            ResultadoAsignacionChoferEnum.Confirmada, reloj.Ahora.AddHours(-6), activa: true);
        a.FechaEntregaDestino = reloj.Ahora.AddHours(-4).AddMinutes(1);
        e.Db.AsignacionesChofer.Add(a);
        await e.Db.SaveChangesAsync();

        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasRecepcion);
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(1, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasRecepcion);
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(0, (await Procesador(e.Db, reloj).RevisarAsync(default)).AlertasRecepcion);

        Assert.Single(e.Db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaRecepcionPendiente));
    }

    [Fact]
    public async Task Revisar_ErrorEnUnEnvio_SigueConLosDemas()
    {
        var (e, reloj) = await EscenarioAsync();
        var ida = await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(30));
        var vuelta = await PendienteAsync(e, escaneadoHace: null, reloj, entregadoHace: TimeSpan.FromHours(30),
            origen: EstadoEnvioCodigos.EnTransportacion, direccion: DireccionEnvioEnum.HaciaFilial);
        // La vuelta de la ida a EN_FILIAL deja de estar configurada.
        var t = await e.Db.TransicionesEstadoEnvio.SingleAsync(x =>
            x.EstadoOrigenId == e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId
            && x.EstadoDestinoId == e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId);
        t.Activo = false;
        await e.Db.SaveChangesAsync();

        var r = await Procesador(e.Db, reloj).RevisarAsync(default);

        Assert.Equal((1, 1), (r.Errores, r.QrVencidos));
        e.Db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(ida)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(vuelta)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Revisar_ConflictoDeConcurrencia_NoDuplicaEvento()
    {
        // Dos instancias del API sobre la misma base: mientras esta revisa, la otra marca la alerta.
        var nombre = Guid.NewGuid().ToString();
        var raiz = new InMemoryDatabaseRoot();
        await using var otra = Contexto(nombre, raiz);
        var interceptor = new OtraInstanciaSeAdelanta(otra);
        await using var db = Contexto(nombre, raiz, interceptor);
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await PendienteAsync(e, escaneadoHace: TimeSpan.FromMinutes(20), reloj);
        interceptor.Activo = true;

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((0, 0), (r.AlertasEscaneo, r.Errores));
        db.ChangeTracker.Clear();
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaEscaneoSinConfirmar));
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(EscenarioCustodia, RelojDePrueba)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        return (e, new RelojDePrueba(Inicio));
    }

    /// <summary>Envío entregado al chofer y esperando su confirmación.</summary>
    private static async Task<Envio> PendienteAsync(
        EscenarioCustodia e, TimeSpan? escaneadoHace, RelojDePrueba reloj, TimeSpan? entregadoHace = null,
        string origen = EstadoEnvioCodigos.EnFilial, DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaTecnologia)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer, direccion);
        var transporte = await e.Db.Transportes.Include(x => x.Interno).SingleAsync(x => x.EnvioId == envio.EnvioId);
        var entregado = reloj.Ahora - (entregadoHace ?? (escaneadoHace ?? TimeSpan.Zero) + TimeSpan.FromMinutes(1));
        transporte.Interno!.FechaEntregaTransportacion = entregado;
        var a = Asignacion(envio, transporte, e.Chofer, e.Estados[origen].EstadoEnvioId,
            ResultadoAsignacionChoferEnum.Pendiente, entregado, activa: true);
        a.FechaPrimerEscaneo = escaneadoHace is null ? null : reloj.Ahora - escaneadoHace;
        e.Db.AsignacionesChofer.Add(a);
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static AsignacionChofer Asignacion(
        Envio envio, Transporte transporte, ChoferInterno chofer, int estadoOrigenId,
        ResultadoAsignacionChoferEnum resultado, DateTime entrega, bool activa) => new()
    {
        EnvioId = envio.EnvioId,
        TransporteId = transporte.TransporteId,
        ChoferInternoId = chofer.ChoferInternoId,
        EstadoOrigenId = estadoOrigenId,
        EntregadoPorUsuarioId = EscenarioCustodia.UsuarioFilial,
        TokenQr = Guid.NewGuid(),
        FechaEntrega = entrega,
        FechaConfirmacion = resultado == ResultadoAsignacionChoferEnum.Confirmada ? entrega : null,
        Resultado = resultado,
        Activa = activa
    };

    internal static ProcesadorAlertasCustodia Procesador(SistemaEnviosDbContext db, TimeProvider reloj) =>
        new(db, new ParametrosSistemaService(db, new UnitOfWork(db), new FakeUserContext(null), AlcanceDePrueba.Crear(db, new FakeUserContext(null)), reloj),
            new CalendarioLaboralService(db, new MemoryCache(new MemoryCacheOptions())),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj, NullLogger<ProcesadorAlertasCustodia>.Instance);

    private static SistemaEnviosDbContext Contexto(string nombre, InMemoryDatabaseRoot raiz, params IInterceptor[] interceptores) => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(nombre, raiz)
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(interceptores)
            .Options);

    /// <summary>
    /// Justo antes de que esta instancia guarde la alerta, la otra la guarda primero; SQL Server le
    /// cambia el RowVersion a la fila y el guardado de esta falla por concurrencia.
    /// </summary>
    private sealed class OtraInstanciaSeAdelanta(SistemaEnviosDbContext otra) : SaveChangesInterceptor
    {
        public bool Activo { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (!Activo) return result;
            Activo = false;
            var a = await otra.AsignacionesChofer.SingleAsync(ct);
            a.FechaAlertaEscaneo = Inicio;

            otra.EventosCustodia.Add(new EventoCustodia
            {
                EnvioId = a.EnvioId, AsignacionChoferId = a.AsignacionChoferId,
                Tipo = TiposEventoCustodia.AlertaEscaneoSinConfirmar, Fecha = Inicio
            });
            await otra.SaveChangesAsync(ct);
            // InMemory no cambia el RowVersion: aquí se lanza lo que SQL Server lanzaría al ver que
            // la fila ya no es la que se leyó.
            throw new DbUpdateConcurrencyException("La otra instancia se adelantó.");
        }
    }
}
