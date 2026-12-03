using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Transportes;

/// <summary>
/// El vínculo automático del chofer con su usuario de AuthManager por el código de empleado
/// (claim <c>code</c>): al iniciar sesión se registra el usuario y, si el código coincide con un
/// chofer activo sin usuario, queda vinculado. No existe vínculo a mano.
/// </summary>
public sealed class VinculoChoferServiceTests
{
    private static readonly string[] RolChofer = ["Chofer"];

    [Fact]
    public async Task Registrar_UsuarioNuevoConCodigo_GuardaCodigoYPosicionYVincula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        var usuario = Guid.NewGuid();

        await Servicio(db, Token(usuario, "Wilkin Rosario", " 3007 ", "Chofer")).RegistrarUsuarioActualAsync();

        var registrado = await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario);
        Assert.Equal("3007", registrado.NumeroEmpleado);
        Assert.Equal("Chofer", registrado.Posicion);
        Assert.True(registrado.EsChofer);
        Assert.True(registrado.Activo);
        Assert.Equal("AUTHMANAGER", registrado.Origen);
        var guardado = await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId);
        Assert.Equal(usuario, guardado.UsuarioId);
        Assert.Equal(usuario, guardado.UsuarioModificacionId);
        Assert.NotNull(guardado.FechaModificacion);
    }

    [Fact]
    public async Task Registrar_SinCodigo_RegistraSinVincular()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        await NuevoChoferAsync(db, "3007");
        var usuario = Guid.NewGuid();
        var antes = await VinculosAsync(db);

        await Servicio(db, Token(usuario, "Wilkin Rosario", null)).RegistrarUsuarioActualAsync();

        var registrado = await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario);
        Assert.Null(registrado.NumeroEmpleado);
        Assert.True(registrado.EsChofer);
        Assert.Equal(antes, await VinculosAsync(db));
    }

    [Fact]
    public async Task Registrar_SinUsuario_NoHaceNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        await Servicio(db, new TokenPrueba(null, "Nadie", null, "3007", null)).RegistrarUsuarioActualAsync();

        Assert.False(await db.UsuariosReferencia.AnyAsync());
    }

    [Fact]
    public async Task Registrar_ChoferInactivo_NoVincula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007", activo: false);
        var usuario = Guid.NewGuid();

        await Servicio(db, Token(usuario, "Wilkin Rosario", "3007")).RegistrarUsuarioActualAsync();

        var guardado = await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId);
        Assert.Null(guardado.UsuarioId);
        Assert.Equal("3007", (await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario)).NumeroEmpleado);
    }

    [Fact]
    public async Task Registrar_ChoferYaVinculadoAOtro_NoLoToca()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var usuario = Guid.NewGuid();

        // El chofer del escenario tiene el código EMP-4101 y ya está vinculado a UsuarioChofer.
        await Servicio(db, Token(usuario, "Otra Persona", "emp-4101")).RegistrarUsuarioActualAsync();

        var guardado = await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == e.Chofer.ChoferInternoId);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, guardado.UsuarioId);
        Assert.Null(guardado.UsuarioModificacionId);
    }

    [Fact]
    public async Task Registrar_UsuarioYaVinculadoAOtroChofer_NoVinculaElSegundo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var segundo = await NuevoChoferAsync(db, "3007");

        // UsuarioChofer ya maneja al chofer EMP-4101; su token trae ahora el código 3007.
        await Servicio(db, Token(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", "3007")).RegistrarUsuarioActualAsync();

        var guardado = await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == segundo.ChoferInternoId);
        Assert.Null(guardado.UsuarioId);
    }

    [Fact]
    public async Task Registrar_CodigoEnRegistroViejo_SeLoQuitaAlViejo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var viejo = Guid.NewGuid();
        db.UsuariosReferencia.Add(Usuario(viejo, "Cuenta Vieja", "3007"));
        await db.SaveChangesAsync();
        var usuario = Guid.NewGuid();

        await Servicio(db, Token(usuario, "Cuenta Nueva", "3007")).RegistrarUsuarioActualAsync();

        Assert.Null((await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == viejo)).NumeroEmpleado);
        Assert.Equal("3007", (await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario)).NumeroEmpleado);
    }

    [Fact]
    public async Task Registrar_UsuarioExistente_ActualizaNombreCorreoYPosicion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var usuario = Guid.NewGuid();
        var registro = Usuario(usuario, "Nombre Viejo", null, esChofer: false);
        registro.Correo = "viejo@adr.local";
        registro.Posicion = "Mensajero";
        registro.FechaUltimaSincronizacion = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        db.UsuariosReferencia.Add(registro);
        await db.SaveChangesAsync();
        var nombreLargo = new string('N', 200);

        await Servicio(db, new TokenPrueba(usuario, nombreLargo, "nuevo@adr.local", "3007", "Chofer II")).RegistrarUsuarioActualAsync();

        var guardado = await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario);
        Assert.Equal(new string('N', 150), guardado.NombreCompleto);
        Assert.Equal("nuevo@adr.local", guardado.Correo);
        Assert.Equal("Chofer II", guardado.Posicion);
        Assert.Equal("3007", guardado.NumeroEmpleado);
        Assert.True(guardado.EsChofer);
        Assert.True(guardado.FechaUltimaSincronizacion > new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Registrar_SinCambios_NoTocaLaFechaDeSincronizacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var usuario = Guid.NewGuid();
        var fecha = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var registro = Usuario(usuario, "Wilkin Rosario", "3007");
        registro.Posicion = "Chofer";
        registro.FechaUltimaSincronizacion = fecha;
        db.UsuariosReferencia.Add(registro);
        await db.SaveChangesAsync();

        await Servicio(db, Token(usuario, "Wilkin Rosario", "3007", "Chofer")).RegistrarUsuarioActualAsync();

        Assert.Equal(fecha, (await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario)).FechaUltimaSincronizacion);
    }

    [Fact]
    public async Task Candidato_IgnoraInactivosYNoChoferes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        var inactivo = Usuario(Guid.NewGuid(), "Inactivo", "3007");
        inactivo.Activo = false;
        db.UsuariosReferencia.AddRange(inactivo, Usuario(Guid.NewGuid(), "No chofer", "3007", esChofer: false));
        await db.SaveChangesAsync();
        var servicio = Servicio(db, Token(Guid.NewGuid(), "Quien consulta", null));

        Assert.Null(await servicio.CandidatoAsync(chofer));

        var bueno = Usuario(Guid.NewGuid(), "El bueno", "3007");
        db.UsuariosReferencia.Add(bueno);
        await db.SaveChangesAsync();
        Assert.Equal(bueno.UsuarioExternoId, (await servicio.CandidatoAsync(chofer))?.UsuarioExternoId);
    }

    [Fact]
    public async Task Candidato_UsuarioVinculadoAOtroChofer_NoEsCandidato()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        db.UsuariosReferencia.Add(Usuario(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", "3007"));
        await db.SaveChangesAsync();

        Assert.Null(await Servicio(db, Token(Guid.NewGuid(), "x", null)).CandidatoAsync(chofer));
    }

    [Fact]
    public async Task IntentarVincular_NoGuarda()
    {
        var nombreBase = Guid.NewGuid().ToString();
        await using var db = Contexto(nombreBase);
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        var usuario = Guid.NewGuid();
        db.UsuariosReferencia.Add(Usuario(usuario, "Wilkin Rosario", "3007"));
        await db.SaveChangesAsync();
        var quien = Guid.NewGuid();

        var vinculado = await Servicio(db, Token(quien, "Transportación", null)).IntentarVincularAsync(chofer, quien);

        Assert.Equal(usuario, vinculado?.UsuarioExternoId);
        Assert.Equal(usuario, chofer.UsuarioId);
        Assert.Equal(quien, chofer.UsuarioModificacionId);
        Assert.True(db.ChangeTracker.HasChanges());
        await using var otro = Contexto(nombreBase);
        Assert.Null((await otro.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId)).UsuarioId);
    }

    [Fact]
    public async Task IntentarVincular_ChoferInactivoOYaVinculado_NoHaceNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var inactivo = await NuevoChoferAsync(db, "3007", activo: false);
        db.UsuariosReferencia.AddRange(Usuario(Guid.NewGuid(), "Wilkin Rosario", "3007"), Usuario(Guid.NewGuid(), "Otra", "EMP-4101"));
        await db.SaveChangesAsync();
        var servicio = Servicio(db, Token(Guid.NewGuid(), "Transportación", null));

        Assert.Null(await servicio.IntentarVincularAsync(inactivo, Guid.NewGuid()));
        Assert.Null(inactivo.UsuarioId);
        Assert.Null(await servicio.IntentarVincularAsync(e.Chofer, Guid.NewGuid()));
        Assert.Equal(EscenarioCustodia.UsuarioChofer, e.Chofer.UsuarioId);
    }

    [Fact]
    public async Task Registrar_CodigoMasLargoQue30_RegistraSinCodigoNiVinculoYAvisa()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var largo = new string('7', 31);
        var chofer = await NuevoChoferAsync(db, largo);
        var usuario = Guid.NewGuid();
        var log = new LogDePrueba();

        await Servicio(db, Token(usuario, "Wilkin Rosario", largo), log: log).RegistrarUsuarioActualAsync();

        var registrado = await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuario);
        Assert.Null(registrado.NumeroEmpleado);
        Assert.Null((await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId)).UsuarioId);
        Assert.Contains(log.Entradas, x => x.Nivel == LogLevel.Warning && x.Mensaje.Contains(usuario.ToString()));
    }

    [Fact]
    public async Task Registrar_ErrorAlGuardar_NoLlegaAlLlamadorYAvisa()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        await NuevoChoferAsync(db, "3007");
        var usuario = Guid.NewGuid();
        var log = new LogDePrueba();

        await Servicio(db, Token(usuario, "Wilkin Rosario", "3007"), new UnidadQueFalla(), log).RegistrarUsuarioActualAsync();

        Assert.False(db.ChangeTracker.HasChanges());
        Assert.False(await db.UsuariosReferencia.AnyAsync(x => x.UsuarioExternoId == usuario));
        Assert.Contains(log.Entradas, x => x.Nivel == LogLevel.Warning && x.Error is DbUpdateException && x.Mensaje.Contains(usuario.ToString()));
    }

    private static VinculoChoferService Servicio(SistemaEnviosDbContext db, IUserContext usuario, IUnitOfWork? uow = null, ILogger<VinculoChoferService>? log = null) =>
        new(db, uow ?? new UnitOfWork(db), usuario, TimeProvider.System, log ?? NullLogger<VinculoChoferService>.Instance);

    /// <summary>Otra pantalla ganó la carrera: la base rechaza lo que se intenta guardar.</summary>
    private sealed class UnidadQueFalla : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new DbUpdateException("Violación de índice único (simulada).");
        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class LogDePrueba : ILogger<VinculoChoferService>
    {
        public List<(LogLevel Nivel, string Mensaje, Exception? Error)> Entradas { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entradas.Add((logLevel, formatter(state, exception), exception));
    }

    private static IUserContext Token(Guid usuario, string nombre, string? codigo, string? posicion = null) =>
        new FakeUserContextConNombre(usuario, nombre, RolChofer, codigo: codigo, posicion: posicion);

    private static SistemaEnviosDbContext Contexto(string nombre) => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(nombre)
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static async Task<ChoferInterno> NuevoChoferAsync(SistemaEnviosDbContext db, string codigo, bool activo = true)
    {
        var chofer = new ChoferInterno { NombreCompleto = "Chofer " + codigo, NumeroEmpleado = codigo, Activo = activo };
        db.ChoferesInternos.Add(chofer);
        await db.SaveChangesAsync();
        return chofer;
    }

    private static UsuarioReferencia Usuario(Guid id, string nombre, string? codigo, bool esChofer = true) => new()
    {
        UsuarioExternoId = id, NombreCompleto = nombre, NumeroEmpleado = codigo, EsChofer = esChofer, Activo = true,
        FechaUltimaSincronizacion = DateTime.UtcNow, Origen = "AUTHMANAGER"
    };

    private static async Task<List<(int, Guid?)>> VinculosAsync(SistemaEnviosDbContext db) =>
        (await db.ChoferesInternos.AsNoTracking().OrderBy(x => x.ChoferInternoId).Select(x => new { x.ChoferInternoId, x.UsuarioId }).ToListAsync())
        .Select(x => (x.ChoferInternoId, x.UsuarioId)).ToList();

    /// <summary>Token con correo, que los fakes compartidos no traen.</summary>
    private sealed class TokenPrueba(Guid? usuario, string? nombre, string? correo, string? codigo, string? posicion) : IUserContext
    {
        public bool IsAuthenticated => usuario.HasValue;
        public Guid? UserId => usuario;
        public string? Subject => usuario?.ToString();
        public string? Email => correo;
        public string? Name => nombre;
        public string? Position => posicion;
        public string? EmployeeCode => codigo;
        public string? Affiliate => null;
        public int? AffiliateId => null;
        public IReadOnlyCollection<string> Roles => RolChofer;
        public IReadOnlyCollection<string> Permissions => [];
    }
}
