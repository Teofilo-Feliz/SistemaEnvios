using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Transportes;

/// <summary>
/// Con PLAN_DIARIO_REQUERIDO encendido, la filial solo guarda en un envío hacia Tecnología un chofer
/// que tiene a esa filial en su ruta de hoy. Solo cuando el chofer cambia: un envío que ya tenía a un
/// chofer fuera de ruta se sigue editando.
/// </summary>
public sealed class RutaDeHoyTransporteTests
{
    private const string FueraDeRuta =
        "Ramón Castillo no tiene a Filial La Vega en su ruta de hoy. Elija uno de los choferes de hoy o solicite un viaje de emergencia.";

    // El servicio de transporte usa la hora real: el plan se siembra para hoy en RD.
    private static DateOnly HoyRd => DiaRd.De(DateTime.UtcNow);

    [Fact]
    public async Task Crear_Encendido_Filial_ChoferFueraDeRuta_Rechazado()
    {
        var x = await EscenarioAsync(encendido: true);
        // José sí lleva a La Vega; Ramón sale hoy, pero a Santiago.
        await PlanAsync(x.Db, HoyRd, x.E.OtroChofer, x.Hilux, [x.E.Filial]);
        await PlanAsync(x.Db, HoyRd, x.E.Chofer, x.Frontier, [x.Santiago]);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(x.Db, Filial()).CrearAsync(Crear(envio, x.E.TipoInterno, x.E.Chofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FueraDeRuta, r.Error);
        Assert.Empty(x.Db.Transportes);
    }

    [Fact]
    public async Task Crear_Encendido_Filial_ChoferEnRuta_Ok()
    {
        var x = await EscenarioAsync(encendido: true);
        await PlanAsync(x.Db, HoyRd, x.E.Chofer, x.Hilux, [x.Santiago, x.E.Filial]);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(x.Db, Filial()).CrearAsync(Crear(envio, x.E.TipoInterno, x.E.Chofer));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(x.E.Chofer.ChoferInternoId, (await x.Db.TransportesInternos.SingleAsync()).ChoferInternoId);
    }

    [Fact]
    public async Task Crear_Encendido_ChoferQueTerminoRuta_Rechazado()
    {
        var x = await EscenarioAsync(encendido: true);
        await PlanAsync(x.Db, HoyRd, x.E.Chofer, x.Hilux, [x.E.Filial], termino: true);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(x.Db, Filial()).CrearAsync(Crear(envio, x.E.TipoInterno, x.E.Chofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FueraDeRuta, r.Error);
    }

    [Fact]
    public async Task Crear_Apagado_CualquierChoferActivo_Ok()
    {
        var x = await EscenarioAsync(encendido: false);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(x.Db, Filial()).CrearAsync(Crear(envio, x.E.TipoInterno, x.E.Chofer));

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Crear_Encendido_GlobalOTransportacion_NoAplica()
    {
        var x = await EscenarioAsync(encendido: true);
        var uno = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);
        // Transportación no alcanza lo que sigue en la filial: un envío hacia Tecnología ya en su custodia.
        var otro = await x.E.EnvioAsync(EstadoEnvioCodigos.EntregadoATransportacion, conTransporte: false);

        var global = await Transportes(x.Db, FakeUserContext.Global(Guid.NewGuid()))
            .CrearAsync(Crear(uno, x.E.TipoInterno, x.E.Chofer));
        var transportacion = await Transportes(x.Db, Transportacion())
            .CrearAsync(Crear(otro, x.E.TipoInterno, x.E.Chofer));

        Assert.True(global.IsSuccess, global.Error);
        Assert.True(transportacion.IsSuccess, transportacion.Error);
    }

    [Fact]
    public async Task Actualizar_Encendido_MismoChoferFueraDeRuta_NoFalla()
    {
        var x = await EscenarioAsync(encendido: true);
        // El envío ya tenía a Ramón (de antes de encender el plan); Ramón no lleva a La Vega hoy.
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var transporte = await x.Db.Transportes.SingleAsync(t => t.EnvioId == envio.EnvioId);

        var r = await Transportes(x.Db, Filial()).ActualizarAsync(
            Actualizar(transporte, x.E.TipoInterno, x.E.Chofer, "Caja sellada."));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Caja sellada.", (await x.Db.Transportes.SingleAsync()).Observaciones);
    }

    [Fact]
    public async Task Actualizar_Encendido_CambiaAChoferFueraDeRuta_Rechazado()
    {
        var x = await EscenarioAsync(encendido: true);
        await PlanAsync(x.Db, HoyRd, x.E.OtroChofer, x.Hilux, [x.E.Filial]);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnFilial, chofer: x.E.OtroChofer);
        var transporte = await x.Db.Transportes.SingleAsync(t => t.EnvioId == envio.EnvioId);

        var r = await Transportes(x.Db, Filial()).ActualizarAsync(Actualizar(transporte, x.E.TipoInterno, x.E.Chofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FueraDeRuta, r.Error);
        Assert.Equal(x.E.OtroChofer.ChoferInternoId, (await x.Db.TransportesInternos.SingleAsync()).ChoferInternoId);
    }

    [Fact]
    public async Task CambiarChoferEntregado_Encendido_FilialAChoferFueraDeRuta_Rechazado()
    {
        var x = await EscenarioAsync(encendido: true);
        await PlanAsync(x.Db, HoyRd, x.E.OtroChofer, x.Hilux, [x.E.Filial]);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer, chofer: x.E.OtroChofer);
        var transporte = await x.Db.Transportes.SingleAsync(t => t.EnvioId == envio.EnvioId);

        var r = await Transportes(x.Db, Filial()).ActualizarAsync(Actualizar(transporte, x.E.TipoInterno, x.E.Chofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FueraDeRuta, r.Error);
        Assert.Equal(x.E.OtroChofer.ChoferInternoId, (await x.Db.TransportesInternos.SingleAsync()).ChoferInternoId);
        Assert.Empty(x.Db.AsignacionesChofer);
    }

    // ---- Los choferes de la ruta de hoy de una filial -------------------------------------------

    [Fact]
    public async Task ChoferesDeRuta_Encendido_SoloLosDeEsaFilialSinTerminar()
    {
        var x = await EscenarioAsync(encendido: true);
        var luis = await ChoferAsync(x.Db, "Luis Peña", "EMP-4201");
        var ana = await ChoferAsync(x.Db, "Ana Cruz", "EMP-4202");
        var pedro = await ChoferAsync(x.Db, "Pedro Inactivo", "EMP-4203");
        var otraCamioneta = await VehiculoAsync(x.Db, "C111111", "Mazda", "BT-50");
        var cuarta = await VehiculoAsync(x.Db, "D222222", "Isuzu", "D-Max");
        await PlanAsync(x.Db, Hoy, x.E.Chofer, x.Hilux, [x.Santiago, x.E.Filial]);  // sí
        await PlanAsync(x.Db, Hoy, x.E.OtroChofer, x.Frontier, [x.Santiago]);      // otra filial
        await PlanAsync(x.Db, Hoy, luis, otraCamioneta, [x.E.Filial], termino: true); // terminó
        await PlanAsync(x.Db, Hoy, ana, null, []);                                     // no sale
        await PlanAsync(x.Db, Hoy, pedro, cuarta, [x.E.Filial]);                       // inactivo después
        await PlanAsync(x.Db, Hoy.AddDays(-1), luis, otraCamioneta, [x.E.Filial]);     // ayer
        pedro.Activo = false;
        await x.Db.SaveChangesAsync();

        var r = await PlanDia(x, Filial()).ChoferesDeRutaAsync(x.E.Filial.UbicacionId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Requerido);
        Assert.Equal([x.E.Chofer.ChoferInternoId], r.Value.Choferes.Select(c => c.ChoferInternoId));
        Assert.Equal("Ramón Castillo", r.Value.Choferes[0].NombreCompleto);
    }

    [Fact]
    public async Task ChoferesDeRuta_Apagado_TodosLosActivos_RequeridoFalse()
    {
        var x = await EscenarioAsync(encendido: false);
        var inactivo = await ChoferAsync(x.Db, "Pedro Inactivo", "EMP-4203");
        inactivo.Activo = false;
        await x.Db.SaveChangesAsync();

        var r = await PlanDia(x, Filial()).ChoferesDeRutaAsync(x.E.Filial.UbicacionId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Requerido);
        Assert.Equal(["José Encarnación", "Ramón Castillo"], r.Value.Choferes.Select(c => c.NombreCompleto));
    }

    [Fact]
    public async Task ChoferesDeRuta_OtraFilial_Forbidden()
    {
        var x = await EscenarioAsync(encendido: true);

        var r = await PlanDia(x, Filial()).ChoferesDeRutaAsync(x.Santiago.UbicacionId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    // ------------------------------------------------------------------------------------------

    // Reloj del plan: 15:00 UTC = 11:00 en RD, 3 de diciembre.
    private static readonly DateOnly Hoy = new(2026, 12, 3);

    private sealed class Contexto
    {
        public required SistemaEnviosDbContext Db { get; init; }
        public required EscenarioCustodia E { get; init; }
        public required Ubicacion Santiago { get; init; }
        public required Vehiculo Hilux { get; init; }
        public required Vehiculo Frontier { get; init; }
    }

    private static async Task<Contexto> EscenarioAsync(bool encendido)
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var santiago = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        db.Ubicaciones.Add(santiago);
        await db.SaveChangesAsync();
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido, encendido ? 1 : 0);
        return new Contexto
        {
            Db = db, E = e, Santiago = santiago,
            Hilux = await VehiculoAsync(db, "A123456", "Toyota", "Hilux"),
            Frontier = await VehiculoAsync(db, "B654321", "Nissan", "Frontier")
        };
    }

    private static IUserContext Filial() => EntregaChoferServiceTests.Filial();

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(Guid.Parse("7a7a7a7a-0000-4000-8000-000000000019"), "Encargado Transportación", 30, "Encargado Transportación");

    private static TransporteService Transportes(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
            usuario, AlcanceDePrueba.Crear(db, usuario));

    private static PlanDiaService PlanDia(Contexto x, IUserContext usuario) =>
        new(x.Db, new UnitOfWork(x.Db), usuario, new RelojDePrueba(new DateTime(2026, 12, 3, 15, 0, 0)),
            AlcanceDePrueba.Crear(x.Db, usuario), new ReglasOperacion(x.Db));

    private static CrearTransporteRequest Crear(Envio envio, TipoTransporte tipo, ChoferInterno chofer) =>
        new() { EnvioId = envio.EnvioId, TipoTransporteId = tipo.TipoTransporteId, ChoferInternoId = chofer.ChoferInternoId };

    private static ActualizarTransporteRequest Actualizar(Transporte t, TipoTransporte tipo, ChoferInterno chofer, string? observaciones = null) =>
        new() { TransporteId = t.TransporteId, TipoTransporteId = tipo.TipoTransporteId, ChoferInternoId = chofer.ChoferInternoId, Observaciones = observaciones };

    private static async Task<Vehiculo> VehiculoAsync(SistemaEnviosDbContext db, string placa, string marca, string modelo)
    {
        var v = new Vehiculo
        {
            Placa = placa, Marca = marca, Modelo = modelo, Color = "Blanco", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = true, FechaCreacion = DateTime.UtcNow
        };
        db.Vehiculos.Add(v);
        await db.SaveChangesAsync();
        return v;
    }

    private static async Task<ChoferInterno> ChoferAsync(SistemaEnviosDbContext db, string nombre, string codigo)
    {
        var c = new ChoferInterno { NombreCompleto = nombre, NumeroEmpleado = codigo, Activo = true };
        db.ChoferesInternos.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    private static async Task PlanAsync(
        SistemaEnviosDbContext db, DateOnly fecha, ChoferInterno chofer, Vehiculo? vehiculo, Ubicacion[] ruta, bool termino = false)
    {
        var plan = new PlanDiaChofer
        {
            Fecha = fecha, ChoferInternoId = chofer.ChoferInternoId, VehiculoId = vehiculo?.VehiculoId,
            TerminoRuta = termino, FechaTerminoRuta = termino ? DateTime.UtcNow : null,
            FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = Guid.NewGuid()
        };
        foreach (var filial in ruta)
            plan.Ruta.Add(new PlanDiaRuta { UbicacionId = filial.UbicacionId, FechaCreacion = DateTime.UtcNow });
        db.PlanesDiaChofer.Add(plan);
        await db.SaveChangesAsync();
    }
}
