using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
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
/// Plan del día: una fila por chofer y día (vehículo + filiales de su ruta). Hoy y días futuros se
/// editan; los pasados solo se consultan. Un vehículo, un solo chofer no terminado por día.
/// </summary>
public sealed class PlanDiaServiceTests
{
    // 15:00 UTC = 11:00 en RD, 3 de diciembre.
    private static readonly DateOnly Hoy = new(2026, 12, 3);
    private static readonly Guid Usuario = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000001");

    [Fact]
    public async Task Obtener_SinFecha_HoyRd_UnaFilaPorChoferActivo()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().ObtenerAsync(null);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Hoy, r.Value!.Fecha);
        Assert.Equal(Hoy, r.Value.Hoy);
        Assert.True(r.Value.Editable);
        // Por nombre: José antes que Ramón.
        Assert.Equal(["José Encarnación", "Ramón Castillo"], r.Value.Filas.Select(f => f.NombreChofer));
        Assert.All(r.Value.Filas, f =>
        {
            Assert.Null(f.VehiculoId);
            Assert.Empty(f.Ruta);
            Assert.True(f.ChoferActivo);
        });
    }

    [Fact]
    public async Task Obtener_HoraRdAntesDeMedianocheUtc_SigueSiendoHoy()
    {
        // 03:00 UTC del 4 = 23:00 del 3 en RD.
        var x = await EscenarioAsync(new DateTime(2026, 12, 4, 3, 0, 0));

        var r = await x.Servicio().ObtenerAsync(null);

        Assert.Equal(Hoy, r.Value!.Fecha);
    }

    [Fact]
    public async Task Obtener_DiaPasado_NoEditable()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().ObtenerAsync(Hoy.AddDays(-1));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Hoy.AddDays(-1), r.Value!.Fecha);
        Assert.Equal(Hoy, r.Value.Hoy);
        Assert.False(r.Value.Editable);
    }

    [Fact]
    public async Task Obtener_ChoferInactivoConFila_ApareceComoInactivo_YLasParadasPorNombre()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.Santiago.UbicacionId, x.E.Filial.UbicacionId))).IsSuccess);
        var chofer = await x.Db.ChoferesInternos.SingleAsync(c => c.ChoferInternoId == x.E.Chofer.ChoferInternoId);
        chofer.Activo = false;
        await x.Db.SaveChangesAsync();

        var fila = (await x.Servicio().ObtenerAsync(Hoy)).Value!.Filas.Single(f => f.ChoferInternoId == x.E.Chofer.ChoferInternoId);

        Assert.False(fila.ChoferActivo);
        Assert.Equal("A123456", fila.Placa);
        Assert.Equal("Toyota Hilux", fila.Vehiculo);
        Assert.Equal(["Filial La Vega", "Filial Santiago"], fila.Ruta.Select(p => p.Nombre));
    }

    [Fact]
    public async Task Guardar_VehiculoYRuta_UnaSolaFila()
    {
        var x = await EscenarioAsync();
        var s = x.Servicio();

        var primero = await s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId));
        var segundo = await s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Frontier.VehiculoId, x.Santiago.UbicacionId));

        Assert.True(primero.IsSuccess, primero.Error);
        Assert.True(segundo.IsSuccess, segundo.Error);
        Assert.Equal(1, await x.Db.PlanesDiaChofer.CountAsync());
        var plan = await x.Db.PlanesDiaChofer.Include(p => p.Ruta).SingleAsync();
        Assert.Equal(Hoy, plan.Fecha);
        Assert.Equal(x.Frontier.VehiculoId, plan.VehiculoId);
        Assert.Equal([x.Santiago.UbicacionId], plan.Ruta.Select(p => p.UbicacionId));
        Assert.Equal("B654321", segundo.Value!.Placa);
        Assert.Equal("Nissan Frontier", segundo.Value.Vehiculo);
        Assert.Equal(["Filial Santiago"], segundo.Value.Ruta.Select(p => p.Nombre));
    }

    [Fact]
    public async Task Guardar_SinVehiculoNiRuta_NoSaleHoy()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(null));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Null(r.Value!.VehiculoId);
        Assert.Empty(r.Value.Ruta);
    }

    [Fact]
    public async Task Guardar_DiaPasado_Rechazado()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().GuardarFilaAsync(Hoy.AddDays(-1), x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Los días pasados solo se consultan.", r.Error);
        Assert.Equal(0, await x.Db.PlanesDiaChofer.CountAsync());
    }

    [Fact]
    public async Task Guardar_ChoferInactivo_Rechazado()
    {
        var x = await EscenarioAsync();
        var chofer = await x.Db.ChoferesInternos.SingleAsync(c => c.ChoferInternoId == x.E.Chofer.ChoferInternoId);
        chofer.Activo = false;
        await x.Db.SaveChangesAsync();

        var inactivo = await x.Servicio().GuardarFilaAsync(Hoy, chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));
        var inexistente = await x.Servicio().GuardarFilaAsync(Hoy, 999, Pedido(x.Hilux.VehiculoId));

        Assert.Equal(ErrorType.Validation, inactivo.ErrorType);
        Assert.Equal("El chofer no existe o está inactivo.", inactivo.Error);
        Assert.Equal("El chofer no existe o está inactivo.", inexistente.Error);
    }

    [Fact]
    public async Task Guardar_RutaSinVehiculo_Rechazado()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(null, x.E.Filial.UbicacionId));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Para darle ruta, elija el vehículo con que sale.", r.Error);
    }

    [Fact]
    public async Task Guardar_VehiculoInactivo_Rechazado()
    {
        var x = await EscenarioAsync();
        var viejo = await VehiculoAsync(x.Db, "C000001", "Mazda", "BT-50", activo: false);

        var inactivo = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(viejo.VehiculoId));
        var inexistente = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(999));

        Assert.Equal(ErrorType.Validation, inactivo.ErrorType);
        Assert.Equal("El vehículo no existe o está inactivo.", inactivo.Error);
        Assert.Equal("El vehículo no existe o está inactivo.", inexistente.Error);
    }

    [Fact]
    public async Task Guardar_TecnologiaOFilialInactiva_Rechazado()
    {
        var x = await EscenarioAsync();

        var tecnologia = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId, x.E.Tecnologia.UbicacionId));
        var inactiva = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.Moca.UbicacionId));
        var inexistente = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, 999));

        foreach (var r in new[] { tecnologia, inactiva, inexistente })
        {
            Assert.Equal(ErrorType.Validation, r.ErrorType);
            Assert.Equal("Solo se agregan a la ruta filiales activas.", r.Error);
        }
        Assert.Equal(0, await x.Db.PlanesDiaChofer.CountAsync());
    }

    [Fact]
    public async Task Guardar_VehiculoConOtroChoferNoTerminado_Conflicto()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);

        var r = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El vehículo A123456 ya está asignado a José Encarnación ese día.", r.Error);
    }

    [Fact]
    public async Task Guardar_MismoVehiculoOtroDia_SePermite()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);

        var r = await x.Servicio().GuardarFilaAsync(Hoy.AddDays(1), x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Guardar_VehiculoDeChoferQueTermino_SePermite()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        await TerminarAsync(x.Db, x.E.OtroChofer.ChoferInternoId);

        var r = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(x.Hilux.VehiculoId, r.Value!.VehiculoId);
    }

    [Fact]
    public async Task Guardar_FilaTerminada_Conflicto()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        await TerminarAsync(x.Db, x.E.Chofer.ChoferInternoId);

        var r = await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Frontier.VehiculoId));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ramón Castillo ya terminó su ruta. Reábrala para cambiar su plan.", r.Error);
    }

    [Fact]
    public async Task Guardar_QuitarUnaFilial_LaQueQuedaConservaSuAuditoria()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId, x.Santiago.UbicacionId))).IsSuccess);
        var antes = (await x.Db.PlanesDiaRuta.AsNoTracking().SingleAsync(p => p.UbicacionId == x.E.Filial.UbicacionId)).FechaCreacion;
        x.Reloj.Avanzar(TimeSpan.FromHours(2));

        var r = await x.Servicio(Guid.NewGuid()).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        var paradas = await x.Db.PlanesDiaRuta.AsNoTracking().ToListAsync();
        var queda = Assert.Single(paradas);
        Assert.Equal(x.E.Filial.UbicacionId, queda.UbicacionId);
        Assert.Equal(antes, queda.FechaCreacion);
        Assert.Equal(Usuario, queda.UsuarioCreacionId);
    }

    [Fact]
    public async Task Guardar_AgregarUnaFilial_LaNuevaLlevaSuAuditoria()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        x.Reloj.Avanzar(TimeSpan.FromHours(1));
        var otro = Guid.NewGuid();

        Assert.True((await x.Servicio(otro).GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId, x.Santiago.UbicacionId))).IsSuccess);

        var nueva = await x.Db.PlanesDiaRuta.AsNoTracking().SingleAsync(p => p.UbicacionId == x.Santiago.UbicacionId);
        Assert.Equal(x.Reloj.Ahora, nueva.FechaCreacion);
        Assert.Equal(otro, nueva.UsuarioCreacionId);
        var plan = await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync();
        Assert.Equal(otro, plan.UsuarioModificacionId);
        Assert.Equal(Usuario, plan.UsuarioCreacionId);
    }

    [Fact]
    public async Task Guardar_DiaFuturo_Permitido()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().GuardarFilaAsync(Hoy.AddDays(3), x.E.Chofer.ChoferInternoId,
            Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Hoy.AddDays(3), (await x.Db.PlanesDiaChofer.SingleAsync()).Fecha);
    }

    [Fact]
    public async Task Guardar_CarreraDelVehiculoEnLaBase_ConflictoClaro()
    {
        var x = await EscenarioAsync();
        var s = new PlanDiaService(x.Db, new UnidadQueFalla("Cannot insert duplicate key row in object 'dbo.PlanesDiaChofer' with unique index 'UX_PlanesDiaChofer_VehiculoActivo'."),
            FakeUserContext.Global(Usuario), x.Reloj, AlcanceDePrueba.Crear(x.Db, FakeUserContext.Global(Usuario)), new ReglasOperacion(x.Db));

        var r = await s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ese vehículo acaba de asignarse a otro chofer. Actualice el plan.", r.Error);
    }

    [Fact]
    public async Task Guardar_OtroErrorDeLaBase_NoSeDisfrazaDeConflicto()
    {
        var x = await EscenarioAsync();
        var s = new PlanDiaService(x.Db, new UnidadQueFalla("The INSERT statement conflicted with the FOREIGN KEY constraint."),
            FakeUserContext.Global(Usuario), x.Reloj, AlcanceDePrueba.Crear(x.Db, FakeUserContext.Global(Usuario)), new ReglasOperacion(x.Db));

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId)));
    }

    [Fact]
    public async Task ChoferesHoy_SoloConVehiculoYSinTerminar()
    {
        var x = await EscenarioAsync();
        var tercero = new ChoferInterno { NombreCompleto = "Luis Peña", NumeroEmpleado = "EMP-4103", Activo = true };
        x.Db.ChoferesInternos.Add(tercero);
        await x.Db.SaveChangesAsync();
        var s = x.Servicio();
        Assert.True((await s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        Assert.True((await s.GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Frontier.VehiculoId))).IsSuccess);
        Assert.True((await s.GuardarFilaAsync(Hoy, tercero.ChoferInternoId, Pedido(null))).IsSuccess);
        // Mañana no cuenta para hoy.
        Assert.True((await s.GuardarFilaAsync(Hoy.AddDays(1), tercero.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        await TerminarAsync(x.Db, x.E.OtroChofer.ChoferInternoId);

        var r = await s.ChoferesHoyAsync();

        Assert.True(r.IsSuccess, r.Error);
        var uno = Assert.Single(r.Value!);
        Assert.Equal(new ChoferPlanHoyResponse(x.E.Chofer.ChoferInternoId, "A123456", "Toyota Hilux"), uno);
    }

    [Fact]
    public async Task RutaDelDia_ChoferesDeFilial_SoloActivosConPlanVigenteQueLaIncluye()
    {
        var x = await EscenarioAsync();
        var s = x.Servicio();
        Assert.True((await s.GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        Assert.True((await s.GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Frontier.VehiculoId, x.Santiago.UbicacionId))).IsSuccess);

        var deLaVega = await RutaDelDia.ChoferesDeFilial(x.Db, Hoy, x.E.Filial.UbicacionId).Select(c => c.ChoferInternoId).ToListAsync();
        var manana = await RutaDelDia.ChoferesDeFilial(x.Db, Hoy.AddDays(1), x.E.Filial.UbicacionId).ToListAsync();
        await TerminarAsync(x.Db, x.E.Chofer.ChoferInternoId);
        var trasTerminar = await RutaDelDia.ChoferesDeFilial(x.Db, Hoy, x.E.Filial.UbicacionId).ToListAsync();

        Assert.Equal([x.E.Chofer.ChoferInternoId], deLaVega);
        Assert.Empty(manana);
        Assert.Empty(trasTerminar);
    }

    [Fact]
    public async Task RutaDelDia_Requerido_PorOmisionApagado()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        Assert.False(await RutaDelDia.RequeridoAsync(db, default));
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido, 1);
        Assert.True(await RutaDelDia.RequeridoAsync(db, default));
    }

    // ---- Copiar el plan de ayer ----------------------------------------------------------------

    [Fact]
    public async Task Copiar_SoloAChoferesSinPlan_NoPisa()
    {
        var x = await EscenarioAsync();
        var ayer = Hoy.AddDays(-1);
        await PlanAsync(x.Db, ayer, x.E.Chofer, x.Hilux, paradas: [(x.E.Filial, false)]);
        await PlanAsync(x.Db, ayer, x.E.OtroChofer, x.Frontier, paradas: [(x.Santiago, false)]);
        // Hoy Ramón ya tiene fila ("no sale"): no se pisa.
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(null))).IsSuccess);

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new CopiaPlanResponse(1, 1), r.Value);
        var deHoy = await x.Db.PlanesDiaChofer.AsNoTracking().Include(p => p.Ruta).Where(p => p.Fecha == Hoy).ToListAsync();
        var ramon = deHoy.Single(p => p.ChoferInternoId == x.E.Chofer.ChoferInternoId);
        Assert.Null(ramon.VehiculoId);
        Assert.Empty(ramon.Ruta);
        var jose = deHoy.Single(p => p.ChoferInternoId == x.E.OtroChofer.ChoferInternoId);
        Assert.Equal(x.Frontier.VehiculoId, jose.VehiculoId);
        Assert.Equal([x.Santiago.UbicacionId], jose.Ruta.Select(p => p.UbicacionId));
        Assert.Equal(Usuario, jose.UsuarioCreacionId);
        Assert.Equal(x.Reloj.Ahora, jose.FechaCreacion);
    }

    [Fact]
    public async Task Copiar_OmiteVehiculoOcupadoOInactivoYChoferInactivo()
    {
        var x = await EscenarioAsync();
        var ayer = Hoy.AddDays(-1);
        var mazda = await VehiculoAsync(x.Db, "C000001", "Mazda", "BT-50");
        var isuzu = await VehiculoAsync(x.Db, "D000001", "Isuzu", "D-Max");
        var luis = await ChoferAsync(x.Db, "Luis Peña", "EMP-4103");
        var pedro = await ChoferAsync(x.Db, "Pedro Díaz", "EMP-4104");
        var ana = await ChoferAsync(x.Db, "Ana Ruiz", "EMP-4105");
        await PlanAsync(x.Db, ayer, x.E.Chofer, x.Hilux);     // Hilux ya lo tiene Ana hoy
        await PlanAsync(x.Db, ayer, x.E.OtroChofer, x.Frontier); // Frontier se deshabilitó
        await PlanAsync(x.Db, ayer, luis, mazda);             // Luis se desactivó
        await PlanAsync(x.Db, ayer, pedro, isuzu);            // este sí se copia
        await PlanAsync(x.Db, ayer, ana, null);               // sin vehículo: ni se copia ni se cuenta
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, ana.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        // Ana ya tiene fila hoy; además su fila de ayer no tiene vehículo.
        (await x.Db.Vehiculos.SingleAsync(v => v.VehiculoId == x.Frontier.VehiculoId)).Activo = false;
        (await x.Db.ChoferesInternos.SingleAsync(c => c.ChoferInternoId == luis.ChoferInternoId)).Activo = false;
        await x.Db.SaveChangesAsync();

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new CopiaPlanResponse(1, 3), r.Value);
        var deHoy = await x.Db.PlanesDiaChofer.AsNoTracking().Where(p => p.Fecha == Hoy)
            .Select(p => new { p.ChoferInternoId, p.VehiculoId }).ToListAsync();
        Assert.Equal(2, deHoy.Count);
        Assert.Contains(deHoy, p => p.ChoferInternoId == pedro.ChoferInternoId && p.VehiculoId == isuzu.VehiculoId);
        Assert.Contains(deHoy, p => p.ChoferInternoId == ana.ChoferInternoId && p.VehiculoId == x.Hilux.VehiculoId);
    }

    [Fact]
    public async Task Copiar_UnVehiculoQueAyerPasoDeUnChoferAOtro_SeCopiaAUnoSolo()
    {
        var x = await EscenarioAsync();
        var ayer = Hoy.AddDays(-1);
        await PlanAsync(x.Db, ayer, x.E.Chofer, x.Hilux, termino: true);
        await PlanAsync(x.Db, ayer, x.E.OtroChofer, x.Hilux);

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new CopiaPlanResponse(1, 1), r.Value);
        // Se queda con quien lo tenía al final del día.
        var copiado = await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync(p => p.Fecha == Hoy);
        Assert.Equal(x.E.OtroChofer.ChoferInternoId, copiado.ChoferInternoId);
    }

    [Fact]
    public async Task Copiar_QuitaFilialInactiva_YNoCopiaTerminoNiEmergencia()
    {
        var x = await EscenarioAsync();
        await PlanAsync(x.Db, Hoy.AddDays(-1), x.E.Chofer, x.Hilux, termino: true, emergencia: true,
            paradas: [(x.E.Filial, true), (x.Moca, false)]);

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new CopiaPlanResponse(1, 0), r.Value);
        var plan = await x.Db.PlanesDiaChofer.AsNoTracking().Include(p => p.Ruta).SingleAsync(p => p.Fecha == Hoy);
        Assert.Equal(x.Hilux.VehiculoId, plan.VehiculoId);
        Assert.False(plan.TerminoRuta);
        Assert.Null(plan.FechaTerminoRuta);
        Assert.False(plan.EsEmergencia);
        var parada = Assert.Single(plan.Ruta);
        Assert.Equal(x.E.Filial.UbicacionId, parada.UbicacionId);
        Assert.False(parada.EsEmergencia);
    }

    [Fact]
    public async Task Copiar_AManana_DesdeHoy()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy.AddDays(1));

        Assert.Equal(new CopiaPlanResponse(1, 0), r.Value);
        Assert.Equal(x.Hilux.VehiculoId, (await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync(p => p.Fecha == Hoy.AddDays(1))).VehiculoId);
    }

    [Fact]
    public async Task Copiar_DiaPasado_Rechazado()
    {
        var x = await EscenarioAsync();
        await PlanAsync(x.Db, Hoy.AddDays(-2), x.E.Chofer, x.Hilux);

        var r = await x.Servicio().CopiarDelDiaAnteriorAsync(Hoy.AddDays(-1));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Los días pasados solo se consultan.", r.Error);
        Assert.Equal(0, await x.Db.PlanesDiaChofer.CountAsync(p => p.Fecha == Hoy.AddDays(-1)));
    }

    // ---- Terminó su ruta ---------------------------------------------------------------------

    [Fact]
    public async Task Terminar_SinEnvios_LiberaElVehiculo()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        x.Reloj.Avanzar(TimeSpan.FromHours(3));

        var r = await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId);
        var otro = await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId));

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.TerminoRuta);
        Assert.Equal(x.Reloj.Ahora, r.Value.FechaTerminoRuta);
        Assert.Equal(x.Hilux.VehiculoId, r.Value.VehiculoId);
        Assert.True(otro.IsSuccess, otro.Error);
    }

    [Fact]
    public async Task Terminar_ConEnviosACargo_Conflicto()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        var envio = await x.E.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(x.E, envio, x.E.Chofer, activa: true);

        var r = await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ramón Castillo tiene envíos a su cargo. Para marcar que terminó su ruta, primero deben entregarse o pasarse a otro chofer.", r.Error);
        Assert.False((await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync()).TerminoRuta);
    }

    [Fact]
    public async Task Terminar_SinPlan_Validacion()
    {
        var x = await EscenarioAsync();
        // Mañana no cuenta, y "no sale" tampoco es plan con vehículo.
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy.AddDays(1), x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(null))).IsSuccess);

        var sinFila = await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId);
        var noSale = await x.Servicio().TerminarRutaAsync(x.E.OtroChofer.ChoferInternoId);

        Assert.Equal(ErrorType.Validation, sinFila.ErrorType);
        Assert.Equal("Ramón Castillo no tiene plan con vehículo hoy.", sinFila.Error);
        Assert.Equal(ErrorType.Validation, noSale.ErrorType);
        Assert.Equal("José Encarnación no tiene plan con vehículo hoy.", noSale.Error);
    }

    [Fact]
    public async Task Terminar_YaTerminada_ExitoSinCambios()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        var primera = await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId);
        x.Reloj.Avanzar(TimeSpan.FromHours(1));

        var segunda = await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId);

        Assert.True(segunda.IsSuccess, segunda.Error);
        Assert.Equal(primera.Value!.FechaTerminoRuta, segunda.Value!.FechaTerminoRuta);
    }

    // ---- Reabrir -----------------------------------------------------------------------------

    [Fact]
    public async Task Reabrir_MismoVehiculoLibre_Deshace()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId, x.E.Filial.UbicacionId))).IsSuccess);
        Assert.True((await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId)).IsSuccess);

        var r = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.TerminoRuta);
        Assert.Null(r.Value.FechaTerminoRuta);
        Assert.Equal(x.Hilux.VehiculoId, r.Value.VehiculoId);
        Assert.Equal(["Filial La Vega"], r.Value.Ruta.Select(p => p.Nombre));
        var plan = await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync();
        Assert.False(plan.TerminoRuta);
        Assert.Null(plan.FechaTerminoRuta);
    }

    [Fact]
    public async Task Reabrir_VehiculoTomado_Conflicto()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        Assert.True((await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId)).IsSuccess);
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);

        var r = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El vehículo A123456 ya lo tiene José Encarnación hoy. Elija otro vehículo libre.", r.Error);
        Assert.True((await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync(p => p.ChoferInternoId == x.E.Chofer.ChoferInternoId)).TerminoRuta);
    }

    [Fact]
    public async Task Reabrir_ConOtroVehiculoLibre()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        Assert.True((await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId)).IsSuccess);
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.OtroChofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);

        var r = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest { VehiculoId = x.Frontier.VehiculoId });

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.TerminoRuta);
        Assert.Equal(x.Frontier.VehiculoId, r.Value.VehiculoId);
        Assert.Equal("B654321", r.Value.Placa);
    }

    [Fact]
    public async Task Reabrir_SinFila_Validacion()
    {
        var x = await EscenarioAsync();

        var r = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest());

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Ramón Castillo no tiene plan hoy.", r.Error);
    }

    [Fact]
    public async Task Reabrir_NoTerminada_ExitoSinCambios()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);

        var r = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest { VehiculoId = x.Frontier.VehiculoId });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(x.Hilux.VehiculoId, r.Value!.VehiculoId);
        Assert.Equal(x.Hilux.VehiculoId, (await x.Db.PlanesDiaChofer.AsNoTracking().SingleAsync()).VehiculoId);
    }

    [Fact]
    public async Task Reabrir_VehiculoInactivo_Validacion()
    {
        var x = await EscenarioAsync();
        Assert.True((await x.Servicio().GuardarFilaAsync(Hoy, x.E.Chofer.ChoferInternoId, Pedido(x.Hilux.VehiculoId))).IsSuccess);
        Assert.True((await x.Servicio().TerminarRutaAsync(x.E.Chofer.ChoferInternoId)).IsSuccess);
        (await x.Db.Vehiculos.SingleAsync(v => v.VehiculoId == x.Hilux.VehiculoId)).Activo = false;
        await x.Db.SaveChangesAsync();

        var mismo = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest());
        var inexistente = await x.Servicio().ReabrirAsync(x.E.Chofer.ChoferInternoId, new ReabrirRutaRequest { VehiculoId = 999 });

        Assert.Equal(ErrorType.Validation, mismo.ErrorType);
        Assert.Equal("El vehículo no existe o está inactivo.", mismo.Error);
        Assert.Equal("El vehículo no existe o está inactivo.", inexistente.Error);
    }

    // ------------------------------------------------------------------------------------------

    private sealed class Contexto
    {
        public required SistemaEnviosDbContext Db { get; init; }
        public required EscenarioCustodia E { get; init; }
        public required RelojDePrueba Reloj { get; init; }
        public required Vehiculo Hilux { get; init; }
        public required Vehiculo Frontier { get; init; }
        public required Ubicacion Santiago { get; init; }
        public required Ubicacion Moca { get; init; }

        public PlanDiaService Servicio(Guid? usuario = null) =>
            new(Db, new UnitOfWork(Db), FakeUserContext.Global(usuario ?? Usuario), Reloj,
                AlcanceDePrueba.Crear(Db, FakeUserContext.Global(usuario ?? Usuario)), new ReglasOperacion(Db));
    }

    private static async Task<Contexto> EscenarioAsync(DateTime? ahora = null)
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var santiago = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var moca = new Ubicacion { Nombre = "Filial Moca", CodigoCentro = "MOCA", Tipo = TipoUbicacionEnum.Filial, Activo = false };
        db.Ubicaciones.AddRange(santiago, moca);
        await db.SaveChangesAsync();
        return new Contexto
        {
            Db = db, E = e, Reloj = new RelojDePrueba(ahora ?? new DateTime(2026, 12, 3, 15, 0, 0)),
            Hilux = await VehiculoAsync(db, "A123456", "Toyota", "Hilux"),
            Frontier = await VehiculoAsync(db, "B654321", "Nissan", "Frontier"),
            Santiago = santiago, Moca = moca
        };
    }

    private static GuardarPlanChoferRequest Pedido(int? vehiculoId, params int[] ubicaciones) =>
        new() { VehiculoId = vehiculoId, UbicacionIds = ubicaciones };

    private static async Task<Vehiculo> VehiculoAsync(SistemaEnviosDbContext db, string placa, string marca, string modelo, bool activo = true)
    {
        var v = new Vehiculo
        {
            Placa = placa, Marca = marca, Modelo = modelo, Color = "Blanco", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = activo, FechaCreacion = DateTime.UtcNow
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

    /// <summary>Una fila del plan directo en la base (los días pasados no se guardan por el servicio).</summary>
    private static async Task PlanAsync(
        SistemaEnviosDbContext db, DateOnly fecha, ChoferInterno chofer, Vehiculo? vehiculo,
        bool termino = false, bool emergencia = false, (Ubicacion Filial, bool Emergencia)[]? paradas = null)
    {
        var plan = new PlanDiaChofer
        {
            Fecha = fecha, ChoferInternoId = chofer.ChoferInternoId, VehiculoId = vehiculo?.VehiculoId,
            TerminoRuta = termino, FechaTerminoRuta = termino ? DateTime.UtcNow : null, EsEmergencia = emergencia,
            FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = Guid.NewGuid()
        };
        foreach (var (filial, esEmergencia) in paradas ?? [])
            plan.Ruta.Add(new PlanDiaRuta { UbicacionId = filial.UbicacionId, EsEmergencia = esEmergencia, FechaCreacion = DateTime.UtcNow });
        db.PlanesDiaChofer.Add(plan);
        await db.SaveChangesAsync();
    }

    /// <summary>Lo que hace "Terminó su ruta", directo en la base.</summary>
    private static async Task TerminarAsync(SistemaEnviosDbContext db, int choferInternoId)
    {
        var plan = await db.PlanesDiaChofer.SingleAsync(p => p.Fecha == Hoy && p.ChoferInternoId == choferInternoId);
        plan.TerminoRuta = true;
        plan.FechaTerminoRuta = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>La base rechaza el guardado con el mensaje dado (la carrera entre dos pantallas).</summary>
    private sealed class UnidadQueFalla(string mensajeDeLaBase) : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new DbUpdateException("An error occurred while saving the entity changes.", new Exception(mensajeDeLaBase));
        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
