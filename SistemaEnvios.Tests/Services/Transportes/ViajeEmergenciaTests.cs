using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Transportes;

/// <summary>
/// Viaje de emergencia: la filial sin chofer en su ruta de hoy lo pide con un motivo, Transportación
/// recibe el aviso al momento y lo atiende agregando la filial al plan de hoy; entonces la parada
/// (y la fila, si es nueva) queda marcada "Emergencia" y el aviso se cierra solo.
/// </summary>
public sealed class ViajeEmergenciaTests
{
    // 15:00 UTC = 11:00 en RD, 3 de diciembre.
    private static readonly DateOnly Hoy = new(2026, 12, 3);
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000031");
    private const string RolTransportacion = "Encargado Transportación";
    private const string Motivo = "Llegaron tres laptops dañadas y no hay chofer hoy";

    [Fact]
    public async Task Solicitar_FilialSinChofer_CreaSolicitudYAvisoATransportacion()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, "  " + Motivo + "  "));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Hoy, r.Value!.Fecha);
        Assert.Equal(x.E.Filial.UbicacionId, r.Value.UbicacionId);
        Assert.Equal("Filial La Vega", r.Value.Filial);
        Assert.Equal(Motivo, r.Value.Motivo);
        Assert.Equal(x.Reloj.Ahora, r.Value.FechaSolicitud);
        Assert.False(r.Value.Atendida);
        Assert.False(r.Value.YaExistia);

        var solicitud = await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync();
        Assert.Equal(EscenarioCustodia.UsuarioFilial, solicitud.SolicitadoPorUsuarioId);
        Assert.Equal(r.Value.SolicitudViajeEmergenciaId, solicitud.SolicitudViajeEmergenciaId);

        var aviso = await x.Db.Notificaciones.AsNoTracking().SingleAsync();
        Assert.Equal("TRANSPORTACION_VIAJE_EMERGENCIA", aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.TipoViajeEmergencia, aviso.Tipo);
        Assert.Equal("Viaje de emergencia solicitado", aviso.Titulo);
        Assert.Equal($"Filial La Vega pidió un viaje de emergencia: {Motivo}", aviso.Mensaje);
        Assert.Equal("TRANSPORTACION", aviso.DestinatarioRol);
        Assert.Null(aviso.EnvioId);
        Assert.Equal(solicitud.SolicitudViajeEmergenciaId, aviso.SolicitudViajeEmergenciaId);
        Assert.Equal(x.Reloj.Ahora, aviso.FechaCreacion);

        Assert.True(Assert.Single((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia).Pendiente);
    }

    [Fact]
    public async Task Solicitar_SegundaVezMismoDia_DevuelveLaMisma_SinAvisoNuevo()
    {
        var x = await EscenarioAsync();
        var primera = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo));
        x.Reloj.Avanzar(TimeSpan.FromMinutes(20));

        var segunda = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, "Otro motivo distinto"));

        Assert.True(segunda.IsSuccess, segunda.Error);
        Assert.True(segunda.Value!.YaExistia);
        Assert.Equal(primera.Value!.SolicitudViajeEmergenciaId, segunda.Value.SolicitudViajeEmergenciaId);
        Assert.Equal(Motivo, segunda.Value.Motivo);
        Assert.Equal(1, await x.Db.SolicitudesViajeEmergencia.CountAsync());
        Assert.Equal(1, await x.Db.Notificaciones.CountAsync());
    }

    [Fact]
    public async Task Solicitar_MotivoCorto_Validacion()
    {
        var x = await EscenarioAsync();
        await ParametrosDePrueba.FijarAsync(x.Db, ParametrosSistemaCodigos.MinCaracteresMotivo, 10);

        var corto = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, "  urgente  "));
        var vacio = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, null));

        Assert.Equal(ErrorType.Validation, corto.ErrorType);
        Assert.Equal("El motivo debe tener entre 10 y 200 caracteres.", corto.Error);
        Assert.Equal(ErrorType.Validation, vacio.ErrorType);
        Assert.Equal("El motivo debe tener entre 10 y 200 caracteres.", vacio.Error);
        Assert.False(await x.Db.SolicitudesViajeEmergencia.AnyAsync());
        Assert.False(await x.Db.Notificaciones.AnyAsync());
    }

    [Fact]
    public async Task Solicitar_Motivo201_Validacion()
    {
        var x = await EscenarioAsync();

        var largo = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, new string('a', 201)));
        var justo = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, new string('a', 200)));

        Assert.Equal(ErrorType.Validation, largo.ErrorType);
        Assert.Equal("El motivo debe tener entre 3 y 200 caracteres.", largo.Error);
        Assert.True(justo.IsSuccess, justo.Error);
    }

    [Fact]
    public async Task Solicitar_UbicacionQueNoEsFilialActiva_Validacion()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio(Global()).SolicitarEmergenciaAsync(Pedido(x.E.Tecnologia.UbicacionId, Motivo));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Solo una filial activa puede pedir un viaje de emergencia.", r.Error);
    }

    [Fact]
    public async Task Solicitar_ConChoferEnRuta_Conflicto()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);

        var r = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Hoy ya hay chofer programado para tu filial.", r.Error);
        Assert.False(await x.Db.SolicitudesViajeEmergencia.AnyAsync());
    }

    [Fact]
    public async Task Solicitar_OtraFilial_Forbidden()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.Santiago.UbicacionId, Motivo));

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.False(await x.Db.SolicitudesViajeEmergencia.AnyAsync());
    }

    [Fact]
    public async Task Solicitar_CarreraEnLaBase_DevuelveLaExistente()
    {
        var x = await EscenarioAsync();
        // Otra pantalla la creó entre la comprobación y el guardado: aquí ya está en la base, pero la
        // unidad de trabajo falla como fallaría el índice único filtrado.
        var existente = new SolicitudViajeEmergencia
        {
            Fecha = Hoy, UbicacionId = x.E.Filial.UbicacionId, Motivo = Motivo,
            SolicitadoPorUsuarioId = Guid.NewGuid(), FechaSolicitud = x.Reloj.Ahora
        };
        var s = new PlanDiaService(x.Db,
            new UnidadQueGuardaOtraAntes(x.Db, existente,
                "Cannot insert duplicate key row in object 'dbo.SolicitudesViajeEmergencia' with unique index 'UX_SolicitudesViajeEmergencia_Abierta'."),
            Filial(), x.Reloj, AlcanceDePrueba.Crear(x.Db, Filial()), new ReglasOperacion(x.Db));

        var r = await s.SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, "Otro motivo distinto"));

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.YaExistia);
        Assert.Equal(Motivo, r.Value.Motivo);
    }

    [Fact]
    public async Task AgregarFilialALaRuta_MarcaEmergenciaYCierraElAviso()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);
        x.Reloj.Avanzar(TimeSpan.FromMinutes(30));

        var r = await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.E.Filial.UbicacionId, x.Santiago.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.EsEmergencia);
        Assert.True(r.Value.Ruta.Single(p => p.UbicacionId == x.E.Filial.UbicacionId).EsEmergencia);
        Assert.False(r.Value.Ruta.Single(p => p.UbicacionId == x.Santiago.UbicacionId).EsEmergencia);
        var solicitud = await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync();
        Assert.True(solicitud.Atendida);
        Assert.Equal(x.Reloj.Ahora, solicitud.FechaAtencion);
        Assert.DoesNotContain((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);
    }

    [Fact]
    public async Task AgregarFilialAUnaFilaQueYaSalia_MarcaSoloLaParada()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.Santiago.UbicacionId))).IsSuccess);
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);

        var r = await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.Santiago.UbicacionId, x.E.Filial.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.EsEmergencia);
        Assert.True(r.Value.Ruta.Single(p => p.UbicacionId == x.E.Filial.UbicacionId).EsEmergencia);
        Assert.True((await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync()).Atendida);
    }

    [Fact]
    public async Task AgregarFilialSinSolicitud_NoMarcaEmergencia()
    {
        var x = await EscenarioAsync();
        // La solicitud es de La Vega; se agrega Santiago.
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);

        var r = await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.Santiago.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.EsEmergencia);
        Assert.False(Assert.Single(r.Value.Ruta).EsEmergencia);
        Assert.False((await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync()).Atendida);
        Assert.Single((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);
    }

    [Fact]
    public async Task AgregarFilialAlPlanDeManana_NoAtiendeLaDeHoy()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);

        var r = await x.Servicio(Global()).GuardarFilaAsync(Hoy.AddDays(1), x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.E.Filial.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.EsEmergencia);
        Assert.False(Assert.Single(r.Value.Ruta).EsEmergencia);
        Assert.False((await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync()).Atendida);
    }

    [Fact]
    public async Task ReabrirUnaFilaQueLlevaLaFilial_MarcaEmergenciaYCierraElAviso()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Global()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Fila(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        var plan = await x.Db.PlanesDiaChofer.SingleAsync();
        plan.TerminoRuta = true;
        plan.FechaTerminoRuta = x.Reloj.Ahora;
        await x.Db.SaveChangesAsync();
        x.Db.ChangeTracker.Clear();
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);

        var r = await x.Servicio(Global()).ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.EsEmergencia);
        Assert.True(Assert.Single(r.Value.Ruta).EsEmergencia);
        Assert.True((await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync()).Atendida);
        Assert.DoesNotContain((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);
    }

    [Fact]
    public async Task CopiarAyer_FilialConSolicitudAbierta_MarcaEmergenciaYCierraElAviso()
    {
        var x = await EscenarioAsync();
        // Ayer: Ramón fue a La Vega y Santiago; José, con otra camioneta, también a La Vega.
        var frontier = new Vehiculo
        {
            Placa = "B654321", Marca = "Nissan", Modelo = "Frontier", Color = "Gris", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = true, FechaCreacion = DateTime.UtcNow
        };
        x.Db.Vehiculos.Add(frontier);
        await x.Db.SaveChangesAsync();
        x.Db.PlanesDiaChofer.AddRange(
            PlanDeAyer(x.E.Chofer.ChoferInternoId, x.Hilux.VehiculoId, x.E.Filial.UbicacionId, x.Santiago.UbicacionId),
            PlanDeAyer(x.E.OtroChofer.ChoferInternoId, frontier.VehiculoId, x.E.Filial.UbicacionId));
        await x.Db.SaveChangesAsync();
        x.Db.ChangeTracker.Clear();
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);
        x.Reloj.Avanzar(TimeSpan.FromMinutes(10));

        var r = await x.Servicio(Global()).CopiarDelDiaAnteriorAsync(Hoy);

        Assert.True(r.IsSuccess, r.Error);
        var deHoy = await x.Db.PlanesDiaChofer.AsNoTracking().Include(p => p.Ruta).Where(p => p.Fecha == Hoy).ToListAsync();
        Assert.Equal(2, deHoy.Count);
        // Una sola solicitud: la atiende una sola fila (la primera copiada); la otra queda normal.
        var emergencia = Assert.Single(deHoy, p => p.EsEmergencia);
        Assert.True(emergencia.Ruta.Single(p => p.UbicacionId == x.E.Filial.UbicacionId).EsEmergencia);
        Assert.DoesNotContain(emergencia.Ruta, p => p.UbicacionId == x.Santiago.UbicacionId && p.EsEmergencia);
        Assert.All(deHoy.Single(p => !p.EsEmergencia).Ruta, p => Assert.False(p.EsEmergencia));
        var solicitud = await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync();
        Assert.True(solicitud.Atendida);
        Assert.Equal(x.Reloj.Ahora, solicitud.FechaAtencion);
        Assert.DoesNotContain((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);
    }

    [Fact]
    public async Task CopiarAManana_NoAtiendeLaDeHoy()
    {
        var x = await EscenarioAsync();
        var plan = PlanDeAyer(x.E.Chofer.ChoferInternoId, x.Hilux.VehiculoId, x.E.Filial.UbicacionId);
        plan.Fecha = Hoy;
        x.Db.PlanesDiaChofer.Add(plan);
        await x.Db.SaveChangesAsync();
        x.Db.ChangeTracker.Clear();
        // La solicitud se mete directo: con La Vega en la ruta de hoy, el servicio no la dejaría pedir.
        x.Db.SolicitudesViajeEmergencia.Add(new SolicitudViajeEmergencia
        {
            Fecha = Hoy, UbicacionId = x.E.Filial.UbicacionId, Motivo = Motivo,
            SolicitadoPorUsuarioId = Guid.NewGuid(), FechaSolicitud = x.Reloj.Ahora
        });
        await x.Db.SaveChangesAsync();
        x.Db.ChangeTracker.Clear();

        var r = await x.Servicio(Global()).CopiarDelDiaAnteriorAsync(Hoy.AddDays(1));

        Assert.True(r.IsSuccess, r.Error);
        var manana = await x.Db.PlanesDiaChofer.AsNoTracking().Include(p => p.Ruta).SingleAsync(p => p.Fecha == Hoy.AddDays(1));
        Assert.False(manana.EsEmergencia);
        Assert.False(Assert.Single(manana.Ruta).EsEmergencia);
        Assert.False((await x.Db.SolicitudesViajeEmergencia.AsNoTracking().SingleAsync()).Atendida);
    }

    private static PlanDiaChofer PlanDeAyer(int choferInternoId, int vehiculoId, params int[] filiales)
    {
        var plan = new PlanDiaChofer
        {
            Fecha = Hoy.AddDays(-1), ChoferInternoId = choferInternoId, VehiculoId = vehiculoId,
            FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = Guid.NewGuid()
        };
        foreach (var f in filiales)
            plan.Ruta.Add(new PlanDiaRuta { UbicacionId = f, FechaCreacion = DateTime.UtcNow });
        return plan;
    }

    [Fact]
    public async Task SolicitudDeAyerNoAtendida_YaNoEsPendiente()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).IsSuccess);
        Assert.Single((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);

        // 05:00 UTC del 4 = 01:00 del 4 en RD: ya es otro día.
        x.Reloj.Avanzar(TimeSpan.FromHours(14));

        Assert.DoesNotContain((await Campana(x)).Items, n => n.Tipo == AvisosDeCustodia.TipoViajeEmergencia);
        // Y hoy puede pedir otra.
        var otra = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo));
        Assert.True(otra.IsSuccess, otra.Error);
        Assert.False(otra.Value!.YaExistia);
        Assert.Equal(Hoy.AddDays(1), otra.Value.Fecha);
    }

    [Fact]
    public async Task ChoferesDeRuta_TraeLaSolicitudAbierta()
    {
        var x = await EscenarioAsync();
        var sin = await x.Servicio(Filial()).ChoferesDeRutaAsync(x.E.Filial.UbicacionId);
        var pedida = await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo));

        var con = await x.Servicio(Filial()).ChoferesDeRutaAsync(x.E.Filial.UbicacionId);

        Assert.True(sin.IsSuccess, sin.Error);
        Assert.Null(sin.Value!.SolicitudAbierta);
        Assert.True(con.IsSuccess, con.Error);
        Assert.Equal(pedida.Value! with { YaExistia = false }, con.Value!.SolicitudAbierta);
    }

    [Fact]
    public async Task Obtener_ListaSolicitudesAbiertasDeEseDia()
    {
        var x = await EscenarioAsync();
        // Ayer, abierta: no es de hoy. Hoy: una atendida y una abierta.
        x.Db.SolicitudesViajeEmergencia.AddRange(
            new SolicitudViajeEmergencia
            {
                Fecha = Hoy.AddDays(-1), UbicacionId = x.Santiago.UbicacionId, Motivo = "De ayer",
                SolicitadoPorUsuarioId = Guid.NewGuid(), FechaSolicitud = x.Reloj.Ahora.AddDays(-1)
            },
            new SolicitudViajeEmergencia
            {
                Fecha = Hoy, UbicacionId = x.Santiago.UbicacionId, Motivo = "Ya atendida",
                SolicitadoPorUsuarioId = Guid.NewGuid(), FechaSolicitud = x.Reloj.Ahora.AddHours(-2),
                Atendida = true, FechaAtencion = x.Reloj.Ahora.AddHours(-1)
            });
        await x.Db.SaveChangesAsync();
        var abierta = (await x.Servicio(Filial()).SolicitarEmergenciaAsync(Pedido(x.E.Filial.UbicacionId, Motivo))).Value!;

        var hoy = await x.Servicio(Global()).ObtenerAsync(null);
        var ayer = await x.Servicio(Global()).ObtenerAsync(Hoy.AddDays(-1));

        Assert.True(hoy.IsSuccess, hoy.Error);
        Assert.Equal([abierta with { YaExistia = false }], hoy.Value!.SolicitudesAbiertas!);
        Assert.Equal(["De ayer"], ayer.Value!.SolicitudesAbiertas!.Select(s => s.Motivo));
    }

    // ------------------------------------------------------------------------------------------

    private sealed class Contexto
    {
        public required SistemaEnviosDbContext Db { get; init; }
        public required EscenarioCustodia E { get; init; }
        public required RelojDePrueba Reloj { get; init; }
        public required Vehiculo Hilux { get; init; }
        public required Ubicacion Santiago { get; init; }

        public PlanDiaService Servicio(IUserContext usuario) =>
            new(Db, new UnitOfWork(Db), usuario, Reloj, AlcanceDePrueba.Crear(Db, usuario), new ReglasOperacion(Db));
    }

    private static async Task<Contexto> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var santiago = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        db.Ubicaciones.Add(santiago);
        var hilux = new Vehiculo
        {
            Placa = "A123456", Marca = "Toyota", Modelo = "Hilux", Color = "Blanco", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = true, FechaCreacion = DateTime.UtcNow
        };
        db.Vehiculos.Add(hilux);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return new Contexto
        {
            Db = db, E = e, Reloj = new RelojDePrueba(new DateTime(2026, 12, 3, 15, 0, 0)),
            Hilux = hilux, Santiago = santiago
        };
    }

    private static SolicitarViajeEmergenciaRequest Pedido(int ubicacionId, string? motivo) =>
        new() { UbicacionId = ubicacionId, Motivo = motivo };

    private static GuardarPlanChoferRequest Fila(int? vehiculoId, params int[] ubicaciones) =>
        new() { VehiculoId = vehiculoId, UbicacionIds = ubicaciones };

    private static IUserContext Filial() => EntregaChoferServiceTests.Filial();

    private static IUserContext Global() => FakeUserContext.Global(UsuarioTransportacion);

    /// <summary>La campana de Transportación, con el reloj del escenario.</summary>
    private static async Task<PaginaResponse<NotificacionResponse>> Campana(Contexto x)
    {
        x.Db.ChangeTracker.Clear();
        if (!x.Db.PerfilesPorPosicion.Any(p => p.Posicion == RolTransportacion))
        {
            x.Db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTransportacion, Perfil = (byte)PerfilAlcance.Transportacion });
            await x.Db.SaveChangesAsync();
        }
        var u = FakeUserContext.ConRoles(UsuarioTransportacion, RolTransportacion, 1, RolTransportacion);
        var r = await new NotificacionService(x.Db, u, AlcanceDePrueba.Crear(x.Db, u), x.Reloj)
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    /// <summary>
    /// Simula la carrera: otra pantalla guarda su solicitud justo antes, y este guardado lo rechaza
    /// el índice único filtrado con el mensaje dado.
    /// </summary>
    private sealed class UnidadQueGuardaOtraAntes(SistemaEnviosDbContext db, SolicitudViajeEmergencia otra, string mensajeDeLaBase)
        : Application.Interfaces.Repositories.IUnitOfWork
    {
        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            db.ChangeTracker.Clear();
            db.SolicitudesViajeEmergencia.Add(otra);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw new DbUpdateException("An error occurred while saving the entity changes.", new Exception(mensajeDeLaBase));
        }
        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
