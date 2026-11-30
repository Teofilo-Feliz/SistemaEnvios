using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Equipos;

/// <summary>
/// El inventario lo gobierna Tecnología: solo ella registra y modifica equipos, y todo equipo nuevo
/// nace en Tecnología, sin filial y sin validar en GLPI, con su fila de historial y su pendiente
/// para GLPI.
/// </summary>
public sealed class AltaDeEquiposTests
{
    private static readonly Guid UsuarioId = Guid.Parse("3b0f6a2e-91d4-4c7a-8e15-6d2c9f0b7a43");
    private const int FilialSantiago = 41;

    [Fact]
    public async Task Crear_PerfilFilial_Forbidden()
    {
        await using var db = await SembrarAsync();
        var suFilial = await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialSantiago);

        var resultado = await Servicio(db, Filial()).CrearAsync(Solicitud(db, suFilial.UbicacionId, "SN-NUEVO"));

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
        Assert.False(await db.Equipos.AnyAsync(x => x.NumeroSerie == "SN-NUEVO"));
        Assert.Empty(db.AsignacionesEquipo);
        Assert.Empty(db.PendientesSincronizacionGlpi);
    }

    [Fact]
    public async Task Crear_Tecnologia_NaceSinFilialSinValidarYConHistorial()
    {
        await using var db = await SembrarAsync();
        var tecnologia = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia);

        var resultado = await Servicio(db, Tecnologia()).CrearAsync(Solicitud(db, tecnologia.UbicacionId, "SN-NUEVO", "10000100"));

        Assert.True(resultado.IsSuccess, resultado.Error);
        var equipo = await db.Equipos.SingleAsync(x => x.EquipoId == resultado.Value);
        Assert.Null(equipo.UbicacionAsignadaId);
        Assert.False(equipo.ValidadoEnGlpi);
        Assert.Equal(EstadoInventarioEquipoEnum.Activo, equipo.EstadoInventario);

        var historial = Assert.Single(await db.AsignacionesEquipo.ToListAsync());
        Assert.Equal(equipo.EquipoId, historial.EquipoId);
        Assert.Equal(AccionInventarioEnum.Alta, historial.Accion);
        Assert.Null(historial.UbicacionAnteriorId);
        Assert.Null(historial.UbicacionNuevaId);
        Assert.Null(historial.EnvioId);
        Assert.Equal(UsuarioId, historial.UsuarioId);

        var pendiente = Assert.Single(await db.PendientesSincronizacionGlpi.ToListAsync());
        Assert.Equal(equipo.EquipoId, pendiente.EquipoId);
        Assert.Equal(AccionInventarioEnum.Alta, pendiente.Operacion);
        Assert.Equal(EstadoSincronizacionGlpiEnum.Pendiente, pendiente.Estado);
        Assert.NotEqual(0, pendiente.EquipoId);
        using var datos = JsonDocument.Parse(pendiente.Datos);
        // El id vive en la columna EquipoId de la cola, no en el JSON (al armarlo aún no existía).
        Assert.False(datos.RootElement.TryGetProperty("equipoId", out _));
        Assert.Equal("10000100", datos.RootElement.GetProperty("codigoActivo").GetString());
        Assert.Equal("SN-NUEVO", datos.RootElement.GetProperty("numeroSerie").GetString());
        Assert.Equal(JsonValueKind.Null, datos.RootElement.GetProperty("ubicacionNuevaId").ValueKind);
    }

    [Fact]
    public async Task Crear_FueraDeTecnologia_Validation()
    {
        await using var db = await SembrarAsync();
        var filial = await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialSantiago);

        var resultado = await Servicio(db, Tecnologia()).CrearAsync(Solicitud(db, filial.UbicacionId, "SN-NUEVO"));

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
        Assert.Equal("Los equipos nuevos se registran en Tecnología.", resultado.Error);
        Assert.False(await db.Equipos.AnyAsync(x => x.NumeroSerie == "SN-NUEVO"));
    }

    [Fact]
    public async Task Crear_ActivoRepetido_Conflict()
    {
        await using var db = await SembrarAsync();
        var tecnologia = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia);

        var resultado = await Servicio(db, Tecnologia()).CrearAsync(Solicitud(db, tecnologia.UbicacionId, "SN-OTRO", "20000200"));

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Empty(db.AsignacionesEquipo);
        Assert.Empty(db.PendientesSincronizacionGlpi);
    }

    [Fact]
    public async Task Actualizar_PerfilFilial_Forbidden()
    {
        await using var db = await SembrarAsync();
        var propio = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-SANTIAGO");

        var resultado = await Servicio(db, Filial()).ActualizarAsync(new ActualizarEquipoRequest
        {
            EquipoId = propio.EquipoId,
            TipoEquipoId = propio.TipoEquipoId,
            UbicacionActualId = propio.UbicacionActualId,
            Marca = propio.Marca,
            Modelo = "Otro modelo",
            NumeroSerie = propio.NumeroSerie,
        });

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
        Assert.Equal("L1", (await db.Equipos.AsNoTracking().FirstAsync(x => x.EquipoId == propio.EquipoId)).Modelo);
    }

    private static IUserContext Tecnologia() => FakeUserContext.Global(UsuarioId);

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(UsuarioId, null, FilialSantiago, "Administrador de Filial");

    private static CrearEquipoRequest Solicitud(SistemaEnviosDbContext db, int ubicacionId, string serie, string? activo = null) => new()
    {
        TipoEquipoId = db.TiposEquipo.First().TipoEquipoId,
        UbicacionActualId = ubicacionId,
        Marca = "Dell",
        Modelo = "Latitude",
        NumeroSerie = serie,
        CodigoActivo = activo,
    };

    private static EquipoService Servicio(SistemaEnviosDbContext db, IUserContext usuario) => new(
        db, new UnitOfWork(db),
        new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(),
        usuario, AlcanceDePrueba.Crear(db, usuario));

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "FIL-A", FilialExternaId = FilialSantiago, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(santiago, tecnologia, tipo);
        await db.SaveChangesAsync();

        db.Equipos.AddRange(
            new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = santiago.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-SANTIAGO" },
            new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId, Marca = "Dell", Modelo = "L2", NumeroSerie = "SN-TEC", CodigoActivo = "20000200" });
        await db.SaveChangesAsync();
        return db;
    }
}
