using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Security;

/// <summary>
/// Mientras el rol "Chofer" no exista en AuthManager, QA puede tratar como chofer a usuarios de
/// prueba listados en configuración. Fuera de esa lista, y sin configuración, nada cambia.
/// </summary>
public sealed class ChoferesDePruebaTests
{
    private static readonly Guid Ramon = Guid.Parse("c0c0c0c0-0000-4000-8000-000000000002");

    [Fact]
    public async Task UsuarioListado_RecibeElRolYElPermisoDeChofer()
    {
        await using var db = await ContextoConRolChoferAsync();

        var r = await Transformacion(db, new ChoferesDePrueba([Ramon.ToString()])).TransformAsync(Principal(Ramon, "ramon@adr.org.do"));

        Assert.Contains(r.FindAll("permissions"), x => x.Value == PermissionNames.TransportesChofer);
        Assert.Contains(ClavesDeAcceso.Roles(r), x => x == ChoferesDePrueba.Rol);
    }

    [Fact]
    public async Task UsuarioListadoPorCorreo_TambienAplica()
    {
        await using var db = await ContextoConRolChoferAsync();

        var r = await Transformacion(db, new ChoferesDePrueba(["RAMON@adr.org.do"])).TransformAsync(Principal(Ramon, "ramon@adr.org.do"));

        Assert.Contains(r.FindAll("permissions"), x => x.Value == PermissionNames.TransportesChofer);
    }

    /// <summary>
    /// Por puesto, para probar con un usuario que ya existe. Sin importar mayúsculas ni tildes:
    /// AuthManager escribe los puestos unas veces con tilde y otras sin ella.
    /// </summary>
    [Theory]
    [InlineData("Encargado de Transportación y Mecánica")]
    [InlineData("ENCARGADO DE TRANSPORTACION Y MECANICA")]
    public async Task UsuarioPorPuesto_RecibeElRolDeChofer(string puestoEnElToken)
    {
        await using var db = await ContextoConRolChoferAsync();
        var choferes = new ChoferesDePrueba(["puesto:Encargado de Transportación y Mecánica"]);

        var r = await Transformacion(db, choferes).TransformAsync(Principal(Ramon, "otro@adr.org.do", puesto: puestoEnElToken));

        Assert.Contains(r.FindAll("permissions"), x => x.Value == PermissionNames.TransportesChofer);
    }

    [Fact]
    public async Task OtroPuesto_NoRecibeNada()
    {
        await using var db = await ContextoConRolChoferAsync();
        var choferes = new ChoferesDePrueba(["puesto:Encargado de Transportación y Mecánica"]);

        var r = await Transformacion(db, choferes).TransformAsync(Principal(Ramon, "otro@adr.org.do", puesto: "Asistente Administrativo"));

        Assert.DoesNotContain(r.FindAll("permissions"), x => x.Value == PermissionNames.TransportesChofer);
    }

    [Fact]
    public async Task UsuarioNoListado_NoRecibeNada()
    {
        await using var db = await ContextoConRolChoferAsync();

        var r = await Transformacion(db, new ChoferesDePrueba([Guid.NewGuid().ToString()])).TransformAsync(Principal(Ramon, "ramon@adr.org.do"));

        Assert.DoesNotContain(r.FindAll("permissions"), x => x.Value == PermissionNames.TransportesChofer);
        Assert.DoesNotContain(ClavesDeAcceso.Roles(r), x => x == ChoferesDePrueba.Rol);
    }

    [Fact]
    public async Task SinConfiguracion_NoCambiaNada()
    {
        await using var db = await ContextoConRolChoferAsync();

        var r = await Transformacion(db, null).TransformAsync(Principal(Ramon, "ramon@adr.org.do"));

        Assert.Empty(r.FindAll("permissions"));
    }

    [Fact]
    public async Task UsuarioQueYaTraeElRol_NoLoDuplica()
    {
        await using var db = await ContextoConRolChoferAsync();
        var principal = Principal(Ramon, "ramon@adr.org.do", "Chofer");

        var r = await Transformacion(db, new ChoferesDePrueba([Ramon.ToString()])).TransformAsync(principal);

        Assert.Single(ClavesDeAcceso.Roles(r), x => x == ChoferesDePrueba.Rol);
    }

    private static PermisosPorPosicionTransformation Transformacion(SistemaEnviosDbContext db, ChoferesDePrueba? choferes) =>
        new(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<PermisosPorPosicionTransformation>.Instance, choferes);

    private static ClaimsPrincipal Principal(Guid sub, string correo, string? rol = null, string puesto = "Chofer de Transportación")
    {
        List<Claim> claims = [new("sub", sub.ToString()), new("email", correo), new("position", puesto)];
        if (rol is not null) claims.Add(new Claim("roles", rol));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Prueba"));
    }

    private static async Task<SistemaEnviosDbContext> ContextoConRolChoferAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.PermisosPorPosicion.Add(new PermisoPosicion { Posicion = "Chofer", Permiso = PermissionNames.TransportesChofer });
        await db.SaveChangesAsync();
        return db;
    }
}
