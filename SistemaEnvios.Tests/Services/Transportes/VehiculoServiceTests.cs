using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Transportes;

/// <summary>
/// Catálogo de vehículos de la institución: todos los datos son obligatorios, la placa es única
/// (normalizada) y un vehículo se deshabilita, no se borra.
/// </summary>
public sealed class VehiculoServiceTests
{
    private const string FaltanDatos = "Placa, marca, modelo, color y tipo de vehículo son obligatorios.";

    [Fact]
    public async Task Crear_NormalizaPlacaYRecorta()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db).CrearAsync(Pedido(placa: " a 123 456 ", marca: " Toyota "));

        Assert.True(r.IsSuccess, r.Error);
        var x = await db.Vehiculos.SingleAsync(v => v.VehiculoId == r.Value);
        Assert.Equal("A123456", x.Placa);
        Assert.Equal("Toyota", x.Marca);
        Assert.True(x.Activo);
    }

    [Fact]
    public async Task Crear_PlacaRepetidaConOtroFormato_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "A123456");

        var r = await Servicio(db).CrearAsync(Pedido(placa: "a123 456"));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ya existe un vehículo con la placa A123456.", r.Error);
    }

    [Fact]
    public async Task Crear_CarreraEnLaPlaca_MismoConflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await new VehiculoService(db, new UnidadQueFalla(), FakeUserContext.Global(Guid.NewGuid()), Reloj())
            .CrearAsync(Pedido(placa: "a123 456"));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ya existe un vehículo con la placa A123456.", r.Error);
    }

    [Theory]
    [InlineData("placa", null)]
    [InlineData("placa", "  ")]
    [InlineData("marca", null)]
    [InlineData("marca", " ")]
    [InlineData("modelo", null)]
    [InlineData("modelo", "")]
    [InlineData("color", null)]
    [InlineData("color", "  ")]
    [InlineData("tipo", null)]
    public async Task Crear_FaltaUnDato_Validacion(string campo, string? valor)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var p = campo switch
        {
            "placa" => Pedido(placa: valor),
            "marca" => Pedido(marca: valor),
            "modelo" => Pedido(modelo: valor),
            "color" => Pedido(color: valor),
            _ => Pedido(sinTipo: true)
        };

        var r = await Servicio(db).CrearAsync(p);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(FaltanDatos, r.Error);
        Assert.False(await db.Vehiculos.AnyAsync());
    }

    [Fact]
    public async Task Crear_TipoFueraDeLista_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db).CrearAsync(Pedido(tipo: (TipoVehiculoEnum)9));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El tipo de vehículo no es válido.", r.Error);
    }

    [Theory]
    [InlineData("placa", "La placa admite hasta 15 caracteres.")]
    [InlineData("marca", "La marca admite hasta 50 caracteres.")]
    [InlineData("modelo", "El modelo admite hasta 50 caracteres.")]
    [InlineData("color", "El color admite hasta 30 caracteres.")]
    public async Task Crear_Largos_Validacion(string campo, string mensaje)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var p = campo switch
        {
            // Los espacios no cuentan: se mide la placa normalizada y los textos recortados.
            "placa" => Pedido(placa: " " + new string('A', 8) + " " + new string('B', 8) + " "),
            "marca" => Pedido(marca: "  " + new string('M', 51) + "  "),
            "modelo" => Pedido(modelo: new string('M', 51)),
            _ => Pedido(color: new string('C', 31))
        };

        var r = await Servicio(db).CrearAsync(p);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(mensaje, r.Error);
    }

    [Fact]
    public async Task Crear_LargosJustosTrasRecortar_Pasa()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db).CrearAsync(Pedido(
            placa: " " + new string('A', 15) + " ", marca: " " + new string('M', 50) + " ",
            modelo: new string('M', 50), color: " " + new string('C', 30) + " "));

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Actualizar_PlacaDeOtro_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "A123456");
        var otro = await VehiculoAsync(db, "B000001");

        var r = await Servicio(db).ActualizarAsync(Pedido(id: otro.VehiculoId, placa: "a 123456"));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ya existe un vehículo con la placa A123456.", r.Error);
    }

    [Fact]
    public async Task Actualizar_CambiaDatos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var v = await VehiculoAsync(db, "A123456");

        var r = await Servicio(db).ActualizarAsync(new GuardarVehiculoRequest
        {
            VehiculoId = v.VehiculoId, Placa = "a123456", Marca = " Nissan ", Modelo = " Frontier ",
            Color = " Gris ", Tipo = TipoVehiculoEnum.Camioneta
        });

        Assert.True(r.IsSuccess, r.Error);
        var x = await db.Vehiculos.AsNoTracking().SingleAsync(y => y.VehiculoId == v.VehiculoId);
        Assert.Equal(("A123456", "Nissan", "Frontier", "Gris", TipoVehiculoEnum.Camioneta),
            (x.Placa, x.Marca, x.Modelo, x.Color, x.Tipo));
        Assert.NotNull(x.FechaModificacion);
        Assert.NotNull(x.UsuarioModificacionId);
    }

    [Fact]
    public async Task Actualizar_NoExiste_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db).ActualizarAsync(Pedido(id: 99));

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("El vehículo no existe.", r.Error);
    }

    [Fact]
    public async Task CambiarActivo_DeshabilitaYHabilita()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var v = await VehiculoAsync(db, "A123456");

        var off = await Servicio(db).CambiarActivoAsync(v.VehiculoId, false);
        var activoTrasApagar = (await db.Vehiculos.AsNoTracking().SingleAsync()).Activo;
        var on = await Servicio(db).CambiarActivoAsync(v.VehiculoId, true);

        Assert.True(off.IsSuccess, off.Error);
        Assert.True(on.IsSuccess, on.Error);
        Assert.False(activoTrasApagar);
        Assert.True((await db.Vehiculos.AsNoTracking().SingleAsync()).Activo);
    }

    [Fact]
    public async Task Deshabilitar_EnPlanDeHoyNoTerminado_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var v = await VehiculoAsync(db, "A123456");
        await PlanAsync(db, Hoy, e.Chofer, v);

        var r = await Servicio(db).CambiarActivoAsync(v.VehiculoId, false);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El vehículo A123456 está en el plan de hoy con Ramón Castillo. Quítelo del plan o marque que terminó su ruta antes de deshabilitarlo.", r.Error);
        Assert.True((await db.Vehiculos.AsNoTracking().SingleAsync()).Activo);
    }

    [Fact]
    public async Task Deshabilitar_SiElChoferTermino_Permitido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var v = await VehiculoAsync(db, "A123456");
        await PlanAsync(db, Hoy, e.Chofer, v, termino: true);

        var r = await Servicio(db).CambiarActivoAsync(v.VehiculoId, false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False((await db.Vehiculos.AsNoTracking().SingleAsync()).Activo);
    }

    [Fact]
    public async Task Deshabilitar_SoloEnPlanDeManana_Permitido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var v = await VehiculoAsync(db, "A123456");
        await PlanAsync(db, Hoy.AddDays(1), e.Chofer, v);
        await PlanAsync(db, Hoy.AddDays(-1), e.OtroChofer, v);

        var r = await Servicio(db).CambiarActivoAsync(v.VehiculoId, false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False((await db.Vehiculos.AsNoTracking().SingleAsync()).Activo);
    }

    [Fact]
    public async Task CambiarActivo_NoExiste_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db).CambiarActivoAsync(99, false);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("El vehículo no existe.", r.Error);
    }

    [Fact]
    public async Task Listar_ConteosIgnoranFiltroActivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "A1");
        await VehiculoAsync(db, "A2");
        await VehiculoAsync(db, "A3", activo: false);

        var r = await Servicio(db).ListarAsync(new ConsultarVehiculosRequest { Activo = false });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("A3", Assert.Single(r.Value!.Pagina.Items).Placa);
        Assert.Equal(1, r.Value.Pagina.TotalItems);
        Assert.Equal(new ConteoVehiculosResponse(3, 2, 1), r.Value.Conteos);
    }

    [Fact]
    public async Task Listar_BuscaPorPlacaMarcaOModelo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "A1", marca: "Toyota", modelo: "Hilux");
        await VehiculoAsync(db, "B2", marca: "Nissan", modelo: "Frontier");
        await VehiculoAsync(db, "C3", marca: "Honda", modelo: "Civic");

        var porPlaca = await PlacasAsync(db, "B2");
        var porMarca = await PlacasAsync(db, "Toyota");
        var porModelo = await PlacasAsync(db, "Civic");
        var conteo = (await Servicio(db).ListarAsync(new ConsultarVehiculosRequest { Search = "Nissan" })).Value!.Conteos;

        Assert.Equal(["B2"], porPlaca);
        Assert.Equal(["A1"], porMarca);
        Assert.Equal(["C3"], porModelo);
        Assert.Equal(new ConteoVehiculosResponse(1, 1, 0), conteo);
    }

    [Fact]
    public async Task Listar_ActivosPrimeroLuegoPorPlaca()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "C3");
        await VehiculoAsync(db, "A1", activo: false);
        await VehiculoAsync(db, "B2");

        Assert.Equal(["B2", "C3", "A1"], await PlacasAsync(db, null));
    }

    [Fact]
    public async Task ListarActivos_SoloActivosPorPlaca()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await VehiculoAsync(db, "C3");
        await VehiculoAsync(db, "A1", activo: false);
        await VehiculoAsync(db, "B2");

        var r = await Servicio(db).ListarActivosAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(["B2", "C3"], r.Value!.Select(x => x.Placa).ToArray());
    }

    private static VehiculoService Servicio(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), FakeUserContext.Global(Guid.NewGuid()), Reloj());

    /// <summary>15:00 UTC = 11:00 en RD, 3 de diciembre.</summary>
    private static RelojDePrueba Reloj() => new(new DateTime(2026, 12, 3, 15, 0, 0));

    private static readonly DateOnly Hoy = new(2026, 12, 3);

    private static async Task PlanAsync(SistemaEnviosDbContext db, DateOnly fecha, ChoferInterno chofer, Vehiculo vehiculo, bool termino = false)
    {
        db.PlanesDiaChofer.Add(new PlanDiaChofer
        {
            Fecha = fecha, ChoferInternoId = chofer.ChoferInternoId, VehiculoId = vehiculo.VehiculoId,
            TerminoRuta = termino, FechaTerminoRuta = termino ? DateTime.UtcNow : null, FechaCreacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static async Task<string[]> PlacasAsync(SistemaEnviosDbContext db, string? search)
    {
        var r = await Servicio(db).ListarAsync(new ConsultarVehiculosRequest { Search = search, PageSize = 100 });
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!.Pagina.Items.Select(x => x.Placa).ToArray();
    }

    private static GuardarVehiculoRequest Pedido(
        int id = 0, string? placa = "A123456", string? marca = "Toyota", string? modelo = "Hilux",
        string? color = "Blanco", TipoVehiculoEnum tipo = TipoVehiculoEnum.Camioneta, bool sinTipo = false) =>
        new() { VehiculoId = id, Placa = placa, Marca = marca, Modelo = modelo, Color = color, Tipo = sinTipo ? null : tipo };

    private static async Task<Vehiculo> VehiculoAsync(
        SistemaEnviosDbContext db, string placa, bool activo = true, string marca = "Toyota", string modelo = "Hilux")
    {
        var v = new Vehiculo
        {
            Placa = placa, Marca = marca, Modelo = modelo, Color = "Blanco", Tipo = TipoVehiculoEnum.Camioneta,
            Activo = activo, FechaCreacion = DateTime.UtcNow
        };
        db.Vehiculos.Add(v);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return v;
    }

    /// <summary>Otra pantalla guardó la misma placa entre la comprobación y el guardado.</summary>
    private sealed class UnidadQueFalla : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new DbUpdateException("Violación de índice único (simulada).");
        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
