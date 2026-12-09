using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Catálogo de parentescos del transporte privado (sección Parentescos de Configuración). El envío
/// guarda el texto, no un id: renombrar o desactivar uno no cambia los envíos viejos. Al crear se
/// acepta solo un parentesco activo; al editar, también el que el transporte ya tenía.
/// </summary>
public sealed class ParentescosTests
{
    private static readonly Guid Transportista = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000004");
    private static IUserContext Global => ModuloConfiguracionTests.Global;
    private static IUserContext DeTransportacion =>
        FakeUserContext.ConRoles(Transportista, "Encargado Transportación", 1, "Encargado Transportación");

    /// <summary>Lo mismo que siembra 20261209_Parentescos.sql: las opciones que tenía la pantalla.</summary>
    internal static readonly string[] Sembrados =
        ["Padre", "Madre", "Hermano/a", "Esposo/a", "Hijo/a", "Tutor", "Representante autorizado", "Otro"];

    // ───────────── Transporte privado ─────────────

    [Fact]
    public async Task CrearTransporte_parentescoActivo_ok()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(db).CrearAsync(Privado(envio, e, "Tutor"));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Tutor", (await db.TransportesPrivados.SingleAsync()).Parentesco);
    }

    [Fact]
    public async Task CrearTransporte_parentescoInactivo_400()
    {
        var (db, e) = await EscenarioAsync();
        await Servicio(db).CambiarActivoAsync(await IdAsync(db, "Tutor"), false);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(db).CrearAsync(Privado(envio, e, "Tutor"));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Seleccione un parentesco de la lista.", r.Error);
        Assert.Empty(db.Transportes);
    }

    [Fact]
    public async Task CrearTransporte_parentescoFueraDelCatalogo_400()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);

        var r = await Transportes(db).CrearAsync(Privado(envio, e, "Vecino"));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Empty(db.Transportes);
    }

    [Fact]
    public async Task EditarTransporte_conservaParentescoYaGuardadoAunqueInactivo()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);
        var id = (await Transportes(db).CrearAsync(Privado(envio, e, "Tutor"))).Value;
        await Servicio(db).CambiarActivoAsync(await IdAsync(db, "Tutor"), false);

        // Corrige la placa sin tocar el parentesco que ya tenía.
        var r = await Transportes(db).ActualizarAsync(Editar(id, e, "Tutor", placa: "B2"));

        Assert.True(r.IsSuccess, r.Error);
        var privado = await db.TransportesPrivados.AsNoTracking().SingleAsync();
        Assert.Equal("Tutor", privado.Parentesco);
        Assert.Equal("B2", privado.PlacaVehiculo);
    }

    [Fact]
    public async Task EditarTransporte_aOtroInactivo_400()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);
        var id = (await Transportes(db).CrearAsync(Privado(envio, e, "Padre"))).Value;
        await Servicio(db).CambiarActivoAsync(await IdAsync(db, "Tutor"), false);

        var r = await Transportes(db).ActualizarAsync(Editar(id, e, "Tutor"));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Padre", (await db.TransportesPrivados.AsNoTracking().SingleAsync()).Parentesco);
    }

    [Fact]
    public async Task Renombrar_noCambiaEnviosViejos()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, conTransporte: false);
        Assert.True((await Transportes(db).CrearAsync(Privado(envio, e, "Tutor"))).IsSuccess);

        var r = await Servicio(db).RenombrarAsync(await IdAsync(db, "Tutor"), new GuardarParentescoRequest { Nombre = "Tutor legal" });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Tutor", (await db.TransportesPrivados.AsNoTracking().SingleAsync()).Parentesco);
        Assert.True(await db.Parentescos.AnyAsync(x => x.Nombre == "Tutor legal"));
    }

    // ───────────── Catálogo ─────────────

    [Fact]
    public async Task NombreRepetido_400()
    {
        var (db, _) = await EscenarioAsync();
        var servicio = Servicio(db);

        var alCrear = await servicio.CrearAsync(new GuardarParentescoRequest { Nombre = "  Madre " });
        var alRenombrar = await servicio.RenombrarAsync(await IdAsync(db, "Padre"), new GuardarParentescoRequest { Nombre = "Madre" });

        Assert.Equal(ErrorType.Validation, alCrear.ErrorType);
        Assert.Equal(ErrorType.Validation, alRenombrar.ErrorType);
        Assert.Equal("Ya existe un parentesco con ese nombre.", alCrear.Error);
        Assert.Equal(Sembrados.Length, await db.Parentescos.CountAsync());
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task NombreVacioOLargo_400()
    {
        var (db, _) = await EscenarioAsync();

        Assert.Equal(ErrorType.Validation, (await Servicio(db).CrearAsync(new GuardarParentescoRequest { Nombre = "  " })).ErrorType);
        Assert.Equal(ErrorType.Validation,
            (await Servicio(db).CrearAsync(new GuardarParentescoRequest { Nombre = new string('a', 51) })).ErrorType);
    }

    [Fact]
    public async Task NoGlobal_403()
    {
        var (db, _) = await EscenarioAsync();
        var servicio = Servicio(db, DeTransportacion);
        var id = await IdAsync(db, "Padre");

        Assert.Equal(ErrorType.Forbidden, (await servicio.ListarAsync()).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.CrearAsync(new GuardarParentescoRequest { Nombre = "Abuelo/a" })).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.RenombrarAsync(id, new GuardarParentescoRequest { Nombre = "Papá" })).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.CambiarActivoAsync(id, false)).ErrorType);
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task ListarActivos_paraCualquiera_enElOrdenSembrado()
    {
        var (db, _) = await EscenarioAsync();
        await Servicio(db).CambiarActivoAsync(await IdAsync(db, "Tutor"), false);

        var r = await Servicio(db, DeTransportacion).ListarActivosAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Sembrados.Where(x => x != "Tutor"), r.Value!.Select(x => x.Nombre));
    }

    [Fact]
    public async Task Crear_vaAlFinalYQuedaActivo()
    {
        var (db, _) = await EscenarioAsync();

        var r = await Servicio(db).CrearAsync(new GuardarParentescoRequest { Nombre = "Abuelo/a" });

        Assert.True(r.IsSuccess, r.Error);
        var lista = (await Servicio(db).ListarAsync()).Value!;
        Assert.Equal("Abuelo/a", lista[^1].Nombre);
        Assert.True(lista[^1].Activo);
    }

    [Fact]
    public async Task CadaCambio_vaAlHistorial()
    {
        var (db, _) = await EscenarioAsync();
        var servicio = Servicio(db);
        var id = (await servicio.CrearAsync(new GuardarParentescoRequest { Nombre = "Abuelo/a" })).Value;

        await servicio.RenombrarAsync(id, new GuardarParentescoRequest { Nombre = "Abuelo o abuela" });
        await servicio.CambiarActivoAsync(id, false);
        // Sin cambio real, sin historial.
        await servicio.CambiarActivoAsync(id, false);
        await servicio.RenombrarAsync(id, new GuardarParentescoRequest { Nombre = "Abuelo o abuela" });

        var cambios = await db.CambiosConfiguracion.OrderBy(x => x.CambioConfiguracionId).ToListAsync();
        Assert.Equal(3, cambios.Count);
        Assert.All(cambios, x => Assert.Equal(SeccionesConfiguracion.Parentescos, x.Seccion));
        Assert.Equal((null, "Creado"), (cambios[0].ValorAnterior, cambios[0].ValorNuevo));
        Assert.Equal(("Abuelo/a", "Abuelo o abuela"), (cambios[1].ValorAnterior, cambios[1].ValorNuevo));
        Assert.Equal(("Activo", "Inactivo"), (cambios[2].ValorAnterior, cambios[2].ValorNuevo));
        Assert.Contains(SeccionesConfiguracion.Parentescos, SeccionesConfiguracion.Todas);
    }

    [Fact]
    public async Task FalloAlGuardar_soloElIndiceUnicoEsRepetido()
    {
        // Dos administradores con el mismo nombre a la vez: lo para el índice único y se dice "ya
        // existe". Cualquier otro fallo de la base sube tal cual, no se disfraza de nombre repetido.
        var (db, _) = await EscenarioAsync();
        var usuario = Global;
        ParentescoService ConFallo(Exception interna) => new(db,
            new UnidadQueFalla(new DbUpdateException("Error al guardar.", interna)), usuario, AlcanceDePrueba.Crear(db, usuario), TimeProvider.System);

        var repetido = await ConFallo(new Exception(
                "Cannot insert duplicate key row in object 'dbo.Parentescos' with unique index 'UX_Parentescos_Nombre'."))
            .CrearAsync(new GuardarParentescoRequest { Nombre = "Vecino/a" });
        await Assert.ThrowsAsync<DbUpdateException>(() => ConFallo(new Exception("Timeout expired."))
            .CrearAsync(new GuardarParentescoRequest { Nombre = "Vecino/a" }));

        Assert.Equal(ErrorType.Validation, repetido.ErrorType);
        Assert.Equal("Ya existe un parentesco con ese nombre.", repetido.Error);
    }

    /// <summary>Una unidad de trabajo cuyo guardado falla siempre con la excepción dada.</summary>
    internal sealed class UnidadQueFalla(Exception fallo) : Application.Interfaces.Repositories.IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromException<int>(fallo);
        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    // ───────────── Apoyo ─────────────

    private static async Task<(SistemaEnviosDbContext Db, EscenarioCustodia E)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        db.Parentescos.AddRange(Sembrados.Select((nombre, i) => new Parentesco { Nombre = nombre, Orden = i + 1, Activo = true }));
        await db.SaveChangesAsync();
        return (db, e);
    }

    private static Task<int> IdAsync(SistemaEnviosDbContext db, string nombre) =>
        db.Parentescos.Where(x => x.Nombre == nombre).Select(x => x.ParentescoId).SingleAsync();

    private static ParentescoService Servicio(SistemaEnviosDbContext db, IUserContext? usuario = null)
    {
        usuario ??= Global;
        return new ParentescoService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), TimeProvider.System);
    }

    private static TransporteService Transportes(SistemaEnviosDbContext db)
    {
        var u = Global;
        return new TransporteService(db, new UnitOfWork(db), new CrearTransporteRequestValidator(),
            new ActualizarTransporteRequestValidator(), u, AlcanceDePrueba.Crear(db, u));
    }

    private static CrearTransporteRequest Privado(Envio envio, EscenarioCustodia e, string parentesco) => new()
    {
        EnvioId = envio.EnvioId, TipoTransporteId = e.TipoPrivado.TipoTransporteId,
        NombreResponsable = "María Pérez", Parentesco = parentesco, DocumentoResponsable = "00112345678", PlacaVehiculo = "A1"
    };

    private static ActualizarTransporteRequest Editar(int transporteId, EscenarioCustodia e, string parentesco, string placa = "A1") => new()
    {
        TransporteId = transporteId, TipoTransporteId = e.TipoPrivado.TipoTransporteId,
        NombreResponsable = "María Pérez", Parentesco = parentesco, DocumentoResponsable = "00112345678", PlacaVehiculo = placa
    };
}
