using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cada tramo (asignación) guarda el vehículo con que salió el chofer: el de su plan de hoy (día de
/// RD) sin terminar, con la placa de ese momento. Sin plan, el tramo queda sin vehículo. No depende
/// del interruptor PLAN_DIARIO_REQUERIDO, y un tramo ya creado nunca cambia de vehículo.
/// </summary>
public sealed class SelloVehiculoTests
{
    private const string Placa = "A123456";

    [Fact]
    public async Task Entrega_ConPlanDeHoy_SellaVehiculoYPlaca()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        var a = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(vehiculo.VehiculoId, a.VehiculoId);
        Assert.Equal(Placa, a.PlacaVehiculoAlMomento);
    }

    [Fact]
    public async Task Entrega_SinPlan_QuedaSinVehiculo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        // El plan de hoy es de otro chofer: el que recibe no tiene.
        await PlanAsync(db, e.OtroChofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        var a = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Null(a.VehiculoId);
        Assert.Null(a.PlacaVehiculoAlMomento);
    }

    [Fact]
    public async Task Entrega_InterruptorApagado_IgualSella()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido, 0);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        var a = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(vehiculo.VehiculoId, a.VehiculoId);
        Assert.Equal(Placa, a.PlacaVehiculoAlMomento);
    }

    [Fact]
    public async Task Entrega_PlanTerminado_NoSella()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd(), termino: true);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        var a = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Null(a.VehiculoId);
        Assert.Null(a.PlacaVehiculoAlMomento);
    }

    [Theory]
    // 03:30 UTC del 4 = 11:30 p. m. del 3 en RD: cuenta el plan del 3, no el del 4.
    [InlineData(3, true)]
    [InlineData(4, false)]
    public async Task Crear_A_las_2330_HoraRd_UsaElDiaRd(int diaDelPlan, bool sella)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, new DateOnly(2026, 12, diaDelPlan));
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var transporte = await db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var fecha = new DateTime(2026, 12, 4, 3, 30, 0, DateTimeKind.Utc);

        var a = await new EntregasAChofer(db).CrearAsync(envio, transporte, e.Chofer,
            e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, EscenarioCustodia.UsuarioFilial, fecha, CancellationToken.None);

        Assert.Equal(sella ? vehiculo.VehiculoId : (int?)null, a.VehiculoId);
        Assert.Equal(sella ? Placa : null, a.PlacaVehiculoAlMomento);
    }

    [Fact]
    public async Task CambioDeChoferEnRuta_SellaElVehiculoDelNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var delAnterior = await VehiculoAsync(db, "B000001");
        var delNuevo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, delAnterior, HoyRd());
        await PlanAsync(db, e.OtroChofer, delNuevo, HoyRd());
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.True(r.IsSuccess, r.Error);
        var nueva = await db.AsignacionesChofer.AsNoTracking().SingleAsync(x => x.Activa);
        Assert.Equal(e.OtroChofer.ChoferInternoId, nueva.ChoferInternoId);
        Assert.Equal(delNuevo.VehiculoId, nueva.VehiculoId);
        Assert.Equal(Placa, nueva.PlacaVehiculoAlMomento);
        // El tramo anterior se creó antes de esta función (sin vehículo) y así sigue: nada falla.
        var anterior = await db.AsignacionesChofer.AsNoTracking().SingleAsync(x => !x.Activa);
        Assert.Null(anterior.VehiculoId);
    }

    [Fact]
    public async Task Salida_VariosEnvios_SellaCadaTramo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var uno = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial, conTransporte: false);
        var dos = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial, conTransporte: false);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(new EntregarSalidaRequest
        {
            ChoferInternoId = e.Chofer.ChoferInternoId,
            EnvioIds = [uno.EnvioId, dos.EnvioId]
        });

        Assert.True(r.IsSuccess, r.Error);
        var asignaciones = await db.AsignacionesChofer.AsNoTracking().ToListAsync();
        Assert.Equal(2, asignaciones.Count);
        Assert.All(asignaciones, a =>
        {
            Assert.Equal(vehiculo.VehiculoId, a.VehiculoId);
            Assert.Equal(Placa, a.PlacaVehiculoAlMomento);
        });
    }

    [Fact]
    public async Task CambiarVehiculoDelPlan_NoTocaElTramoYaCreado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        var otro = await VehiculoAsync(db, "C999999");
        var plan = await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var r = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(r.IsSuccess, r.Error);

        // A mitad del día el plan cambia de vehículo, y al viejo le corrigen la placa.
        plan.VehiculoId = otro.VehiculoId;
        vehiculo.Placa = "A123457";
        await db.SaveChangesAsync();

        var a = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(vehiculo.VehiculoId, a.VehiculoId);
        Assert.Equal(Placa, a.PlacaVehiculoAlMomento);
    }

    [Fact]
    public async Task LineaDeTiempo_EventoDelTramo_TraePlacaYVehiculo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(entrega.IsSuccess, entrega.Error);
        var tramo = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        db.EventosCustodia.Add(new EventoCustodia
        {
            EnvioId = envio.EnvioId, AsignacionChoferId = tramo.AsignacionChoferId, Tipo = TiposEventoCustodia.Escaneo,
            Fecha = DateTime.UtcNow, Observaciones = "con tramo"
        });
        db.EventosCustodia.Add(new EventoCustodia
        {
            EnvioId = envio.EnvioId, ChoferInternoId = e.Chofer.ChoferInternoId, Tipo = TiposEventoCustodia.Escaneo,
            Fecha = DateTime.UtcNow, Observaciones = "sin tramo"
        });
        await db.SaveChangesAsync();

        var r = await Monitor(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial)).ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        var conTramo = r.Value!.Single(x => x.Observaciones == "con tramo");
        Assert.Equal(Placa, conTramo.PlacaVehiculo);
        Assert.Equal("Toyota Hilux", conTramo.Vehiculo);
        var sinTramo = r.Value!.Single(x => x.Observaciones == "sin tramo");
        Assert.Null(sinTramo.PlacaVehiculo);
        Assert.Null(sinTramo.Vehiculo);
        var estados = r.Value!.Where(x => x.Clase == "ESTADO").ToList();
        Assert.NotEmpty(estados);
        Assert.All(estados, x =>
        {
            Assert.Null(x.PlacaVehiculo);
            Assert.Null(x.Vehiculo);
        });
    }

    [Fact]
    public async Task HistorialChoferes_TramoCerrado_TraePlaca()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vehiculo = await VehiculoAsync(db, Placa);
        await PlanAsync(db, e.Chofer, vehiculo, HoyRd());
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(entrega.IsSuccess, entrega.Error);
        // Cerrado como lo deja Transportación al confirmar la entrega en la sede.
        var tramo = await db.AsignacionesChofer.SingleAsync();
        tramo.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        tramo.Activa = false;
        tramo.FechaFin = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var r = await Choferes(db, new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"],
            [PermissionNames.TransportesChofer])).ListarHistorialAsync(null, null);

        Assert.True(r.IsSuccess, r.Error);
        var cerrada = Assert.Single(r.Value!);
        Assert.Equal(Placa, cerrada.PlacaVehiculo);
        Assert.Equal("Toyota Hilux", cerrada.Vehiculo);
    }

    // Los mismos argumentos que ChoferServiceTests.Servicio.
    private static ChoferService Choferes(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());

    private static MonitorCustodiaService Monitor(SistemaEnviosDbContext db, IUserContext usuario)
    {
        var alcance = AlcanceDePrueba.Crear(db, usuario);
        return new MonitorCustodiaService(db, alcance, new NotificacionService(db, usuario, alcance),
            new RelojDePrueba(DateTime.UtcNow));
    }

    private static DateOnly HoyRd() => DiaRd.Hoy(TimeProvider.System);

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId,
            "Administrador de Filial");

    private static async Task<Vehiculo> VehiculoAsync(SistemaEnviosDbContext db, string placa)
    {
        var v = new Vehiculo
        {
            Placa = placa, Marca = "Toyota", Modelo = "Hilux", Color = "Blanco", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = true, FechaCreacion = DateTime.UtcNow
        };
        db.Vehiculos.Add(v);
        await db.SaveChangesAsync();
        return v;
    }

    private static async Task<PlanDiaChofer> PlanAsync(
        SistemaEnviosDbContext db, ChoferInterno chofer, Vehiculo vehiculo, DateOnly fecha, bool termino = false)
    {
        var plan = new PlanDiaChofer
        {
            Fecha = fecha, ChoferInternoId = chofer.ChoferInternoId, VehiculoId = vehiculo.VehiculoId,
            TerminoRuta = termino, FechaTerminoRuta = termino ? DateTime.UtcNow : null, FechaCreacion = DateTime.UtcNow
        };
        db.PlanesDiaChofer.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }
}
