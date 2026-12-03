using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Services.Configuracion;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Un envío que espera chofer (sin transporte) se entrega eligiendo el chofer en el momento: se
/// registra el transporte institucional con ese chofer y se entrega, todo o nada. Con el plan del
/// día encendido, la filial solo puede elegir un chofer que la tiene en su ruta de hoy (la regla
/// de CrearAsync). Un envío que ya tiene chofer se entrega como siempre, sin mirar la ruta.
/// </summary>
public sealed class EntregaSinChoferTests
{
    private const string FueraDeRuta =
        "Ramón Castillo no tiene a Filial La Vega en su ruta de hoy. Elija uno de los choferes de hoy o solicite un viaje de emergencia.";

    // El servicio de transporte usa la hora real: el plan se siembra para hoy en RD.
    private static DateOnly HoyRd => DiaRd.De(DateTime.UtcNow);

    [Fact]
    public async Task SinTransporte_ConChoferDeRuta_CreaTransporteYEntrega()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: true);
        await PlanAsync(db, e.Chofer, [e.Filial]);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Entregar(db, envio, e.Chofer);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var transporte = await db.Transportes.AsNoTracking().Include(x => x.Interno).SingleAsync();
        Assert.Equal(e.TipoInterno.TipoTransporteId, transporte.TipoTransporteId);
        Assert.Equal(e.Chofer.ChoferInternoId, transporte.Interno!.ChoferInternoId);
        var asignacion = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.True(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, asignacion.Resultado);
        Assert.Equal(e.Chofer.ChoferInternoId, asignacion.ChoferInternoId);
        Assert.Equal(transporte.TransporteId, asignacion.TransporteId);
    }

    [Fact]
    public async Task SinTransporte_Encendido_ChoferFueraDeRuta_RechazadoYNoQuedaTransporte()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: true);
        // José lleva a La Vega hoy; Ramón no sale hoy.
        await PlanAsync(db, e.OtroChofer, [e.Filial]);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Entregar(db, envio, e.Chofer);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FueraDeRuta, r.Error);
        Assert.Empty(db.Transportes.AsNoTracking());
        Assert.Empty(db.AsignacionesChofer.AsNoTracking());
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task SinTransporte_Apagado_CualquierActivo_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: false);
        // Sin plan para nadie: apagado, cualquier chofer activo sirve.
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Entregar(db, envio, e.OtroChofer);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(e.OtroChofer.ChoferInternoId, (await db.TransportesInternos.AsNoTracking().SingleAsync()).ChoferInternoId);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task SinTransporte_SinChofer_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: true);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await EntregaChoferServiceTests.Servicio(db, EntregaChoferServiceTests.Filial())
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El envío no tiene chofer. Elija el chofer que se lo lleva.", r.Error);
        Assert.Empty(db.Transportes.AsNoTracking());
        Assert.Empty(db.AsignacionesChofer.AsNoTracking());
    }

    [Fact]
    public async Task ConTransporte_Encendido_ChoferDeOtroDia_NoSeBloquea()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: true);
        // Ramón tenía a La Vega ayer, no hoy; el envío ya era suyo.
        await PlanAsync(db, e.Chofer, [e.Filial], HoyRd.AddDays(-1));
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var sinElegir = await EntregaChoferServiceTests.Servicio(db, EntregaChoferServiceTests.Filial())
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(sinElegir.IsSuccess, sinElegir.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task ConTransporte_MismoChofer_NoSeBloquea()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: true);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Entregar(db, envio, e.Chofer);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Single(db.Transportes.AsNoTracking());
    }

    [Fact]
    public async Task ConTransporte_ChoferDistinto_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioAsync(db, encendido: false);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Entregar(db, envio, e.OtroChofer);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El envío ya tiene chofer. Para cambiarlo use Cambiar chofer.", r.Error);
        Assert.Empty(db.AsignacionesChofer.AsNoTracking());
        Assert.Equal(e.Chofer.ChoferInternoId, (await db.TransportesInternos.AsNoTracking().SingleAsync()).ChoferInternoId);
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    private static Task<Result<EntregaChoferEstadoResponse>> Entregar(
        SistemaEnviosDbContext db, Envio envio, ChoferInterno chofer) =>
        EntregaChoferServiceTests.Servicio(db, EntregaChoferServiceTests.Filial())
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest { ChoferInternoId = chofer.ChoferInternoId });

    private static async Task<EscenarioCustodia> EscenarioAsync(SistemaEnviosDbContext db, bool encendido)
    {
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido, encendido ? 1 : 0);
        return e;
    }

    private static async Task PlanAsync(
        SistemaEnviosDbContext db, ChoferInterno chofer, Ubicacion[] ruta, DateOnly? fecha = null)
    {
        // Un plan vigente lleva vehículo: sin él no cuenta como ruta de hoy.
        var vehiculo = new Vehiculo
        {
            Placa = $"P{chofer.ChoferInternoId:000000}", Marca = "Toyota", Modelo = "Hilux", Color = "Blanco",
            Tipo = TipoVehiculoEnum.Camioneta, Activo = true, FechaCreacion = DateTime.UtcNow
        };
        db.Vehiculos.Add(vehiculo);
        await db.SaveChangesAsync();
        var plan = new PlanDiaChofer
        {
            Fecha = fecha ?? HoyRd, ChoferInternoId = chofer.ChoferInternoId, VehiculoId = vehiculo.VehiculoId,
            FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = Guid.NewGuid()
        };
        foreach (var filial in ruta)
            plan.Ruta.Add(new PlanDiaRuta { UbicacionId = filial.UbicacionId, FechaCreacion = DateTime.UtcNow });
        db.PlanesDiaChofer.Add(plan);
        await db.SaveChangesAsync();
    }
}
