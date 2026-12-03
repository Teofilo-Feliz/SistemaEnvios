using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Seguridad;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Seguridad;

/// <summary>
/// El perfil se pide en cada inicio de sesión: ahí se registra al chofer y se vincula por su código
/// de empleado. Solo quien entra con el permiso del chofer; su perfil de alcance no importa.
/// </summary>
public sealed class PerfilRegistraChoferTests
{
    [Fact]
    public async Task Perfil_ConPermisoChofer_RegistraYVincula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        var usuarioId = Guid.NewGuid();
        var usuario = new FakeUserContextConNombre(usuarioId, "Wilkin Rosario", ["Chofer"], [PermissionNames.TransportesChofer], codigo: "3007");

        var resultado = await Servicio(db, usuario).ObtenerAsync();

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.True((await db.UsuariosReferencia.AsNoTracking().SingleAsync(x => x.UsuarioExternoId == usuarioId)).EsChofer);
        Assert.Equal(usuarioId, (await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId)).UsuarioId);
    }

    [Fact]
    public async Task Perfil_SinPermisoChofer_NoRegistra()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "3007");
        var usuarioId = Guid.NewGuid();
        var usuario = new FakeUserContextConNombre(usuarioId, "Wilkin Rosario", ["Chofer"], codigo: "3007");

        var resultado = await Servicio(db, usuario).ObtenerAsync();

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.False(await db.UsuariosReferencia.AnyAsync(x => x.UsuarioExternoId == usuarioId));
        Assert.Null((await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId)).UsuarioId);
    }

    /// <summary>
    /// El encargado de Transportación que también maneja (caso Amatos): su perfil es Transportación,
    /// pero entra con el permiso del chofer, así que se vincula igual.
    /// </summary>
    [Fact]
    public async Task Perfil_TransportacionYChofer_SeVincula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await NuevoChoferAsync(db, "EMP-4110");
        var usuarioId = Guid.NewGuid();
        var usuario = new FakeUserContextConNombre(usuarioId, "Luis Amatos", ["Encargado Transportación"],
            [PermissionNames.TransportesChofer], codigo: "emp-4110", posicion: "Encargado Transportación");

        var resultado = await Servicio(db, usuario).ObtenerAsync();

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal("Transportacion", resultado.Value!.Perfil);
        Assert.Equal(usuarioId, (await db.ChoferesInternos.AsNoTracking().SingleAsync(x => x.ChoferInternoId == chofer.ChoferInternoId)).UsuarioId);
    }

    private static PerfilUsuarioService Servicio(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, usuario, AlcanceDePrueba.Crear(db, usuario),
            new VinculoChoferService(db, new UnitOfWork(db), usuario, TimeProvider.System, NullLogger<VinculoChoferService>.Instance));

    private static async Task<ChoferInterno> NuevoChoferAsync(SistemaEnviosDbContext db, string codigo)
    {
        var chofer = new ChoferInterno { NombreCompleto = "Chofer " + codigo, NumeroEmpleado = codigo, Activo = true };
        db.ChoferesInternos.Add(chofer);
        await db.SaveChangesAsync();
        return chofer;
    }
}
