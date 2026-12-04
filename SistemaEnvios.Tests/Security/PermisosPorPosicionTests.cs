using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Security;

/// <summary>
/// AuthManager emite permisos de otra aplicación ("evaluador"). Los permisos de este sistema se
/// derivan de los ROLES del usuario contra PermisosPorPosicion, y se inyectan como claims para que
/// [Authorize] los vea.
///
/// La posición no otorga: es un cargo de recursos humanos que no se puede revocar desde donde se
/// administran los accesos. Por eso el principal de estas pruebas siempre trae una posición que
/// no está mapeada, para que se vea que no influye.
/// </summary>
public sealed class PermisosPorPosicionTests
{
    [Fact]
    public async Task Rol_Mapeado_OtorgaSusPermisos()
    {
        await using var db = await CrearContextoAsync(
            ("Asistente Administrativo", PermissionNames.EnviosConsultar),
            ("Asistente Administrativo", PermissionNames.EnviosCrear));

        var permisos = await TransformarAsync(db, "Asistente Administrativo", "evaluador");

        Assert.Contains(PermissionNames.EnviosConsultar, permisos);
        Assert.Contains(PermissionNames.EnviosCrear, permisos);
    }

    [Fact]
    public async Task PermisoAjeno_DelTokenNoSePropaga()
    {
        await using var db = await CrearContextoAsync(("Asistente Administrativo", PermissionNames.EnviosConsultar));

        var permisos = await TransformarAsync(db, "Asistente Administrativo", "evaluador");

        Assert.DoesNotContain("evaluador", permisos);
    }

    [Fact]
    public async Task PermisoPropio_DelTokenSeConserva()
    {
        await using var db = await CrearContextoAsync();

        var permisos = await TransformarAsync(db, "Cargo Desconocido", PermissionNames.CatalogosAdministrar);

        Assert.Equal([PermissionNames.CatalogosAdministrar], permisos);
    }

    [Fact]
    public async Task RolSinMapeo_NoOtorgaNada()
    {
        await using var db = await CrearContextoAsync(("Asistente Administrativo", PermissionNames.EnviosConsultar));

        var permisos = await TransformarAsync(db, "Cargo Desconocido", "evaluador");

        Assert.Empty(permisos);
    }

    [Fact]
    public async Task Rol_SeComparaSinDistinguirEspaciosSobrantes()
    {
        await using var db = await CrearContextoAsync(("Encargado de Transportacion", PermissionNames.TransportesConfirmar));

        var permisos = await TransformarAsync(db, "  Encargado de Transportacion  ", "");

        Assert.Contains(PermissionNames.TransportesConfirmar, permisos);
    }

    [Fact]
    public async Task Transformar_DosVeces_NoDuplicaPermisos()
    {
        await using var db = await CrearContextoAsync(("Asistente Administrativo", PermissionNames.EnviosConsultar));
        var transformacion = new PermisosPorPosicionTransformation(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<PermisosPorPosicionTransformation>.Instance);
        var principal = Principal("Asistente Administrativo", "evaluador");

        var unaVez = await transformacion.TransformAsync(principal);
        var dosVeces = await transformacion.TransformAsync(unaVez);

        Assert.Single(dosVeces.FindAll("permissions"), x => x.Value == PermissionNames.EnviosConsultar);
    }

    [Fact]
    public async Task RolGlobal_TieneTodosLosPermisosAunqueLeFalteLaFila()
    {
        await using var db = await CrearContextoAsync(("SuperAdministrador", PermissionNames.EnviosConsultar));
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "SuperAdministrador", Perfil = (byte)PerfilAlcance.Global });
        await db.SaveChangesAsync();

        var permisos = await TransformarAsync(db, "SuperAdministrador", "");

        Assert.Contains(PermissionNames.TransportesAdministrar, permisos);
        Assert.Contains(PermissionNames.CatalogosAdministrar, permisos);
        Assert.Contains(PermissionNames.ParametrosAdministrar, permisos);
        // No se vuelve chofer: ese permiso lo registraría en la flota al cargar su perfil.
        Assert.DoesNotContain(PermissionNames.TransportesChofer, permisos);
    }

    [Fact]
    public async Task AlcanceGlobalPorPermiso_TambienTieneTodosLosPermisos()
    {
        await using var db = await CrearContextoAsync();

        var permisos = await TransformarAsync(db, "Cargo Desconocido", PermissionNames.AlcanceGlobal);

        Assert.Contains(PermissionNames.TransportesAdministrar, permisos);
        Assert.DoesNotContain(PermissionNames.TransportesChofer, permisos);
    }

    [Fact]
    public async Task RolNoGlobal_NoRecibePermisosDeMas()
    {
        await using var db = await CrearContextoAsync(("Encargado Transportación", PermissionNames.TransportesConfirmar));
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "Encargado Transportación", Perfil = (byte)PerfilAlcance.Transportacion });
        await db.SaveChangesAsync();

        var permisos = await TransformarAsync(db, "Encargado Transportación", "");

        Assert.Equal([PermissionNames.TransportesConfirmar], permisos);
    }

    private static async Task<string[]> TransformarAsync(SistemaEnviosDbContext db, string rol, string permisos)
    {
        var transformacion = new PermisosPorPosicionTransformation(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<PermisosPorPosicionTransformation>.Instance);
        var resultado = await transformacion.TransformAsync(Principal(rol, permisos));
        return resultado.FindAll("permissions").Select(x => x.Value).ToArray();
    }

    private static ClaimsPrincipal Principal(string rol, string permisos)
    {
        List<Claim> claims = [new("roles", rol), new("position", "Cargo de recursos humanos")];
        if (!string.IsNullOrEmpty(permisos)) claims.Add(new Claim("permissions", permisos));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Prueba"));
    }

    private static async Task<SistemaEnviosDbContext> CrearContextoAsync(params (string Posicion, string Permiso)[] mapeo)
    {
        var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        db.PermisosPorPosicion.AddRange(mapeo.Select(x => new PermisoPosicion { Posicion = x.Posicion, Permiso = x.Permiso }));
        await db.SaveChangesAsync();
        return db;
    }
}