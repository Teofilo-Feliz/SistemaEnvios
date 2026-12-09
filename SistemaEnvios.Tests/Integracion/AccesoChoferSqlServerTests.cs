using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El rol de chofer de AuthManager (20261106_RolChofer.sql): resuelve al perfil Chofer y solo
/// puede lo del chofer. Si el script no corrió, el chofer entra y no ve nada.
/// </summary>
public sealed class AccesoChoferSqlServerTests
{
    private const string RolDelToken = "Chofer";

    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    [SkippableFact]
    public async Task ElRolDeChoferResuelveAlPerfilChofer()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var perfil = await new AlcanceEnvios(db, new FakeUserContext(Guid.NewGuid(), roles: [RolDelToken]),
            new MemoryCache(new MemoryCacheOptions()), NullLogger<AlcanceEnvios>.Instance).ResolverPerfilAsync();

        Assert.Equal(PerfilAlcance.Chofer, perfil);
    }

    [SkippableFact]
    public async Task ElChoferSoloTieneSuPermiso()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var permisos = await db.PermisosPorPosicion.AsNoTracking()
            .Where(x => x.Posicion == RolDelToken).Select(x => x.Permiso).ToListAsync();

        Assert.Equal([PermissionNames.TransportesChofer], permisos);
    }

    /// <summary>
    /// El modelo de EF también declara el CHECK: una base creada desde el modelo (las pruebas de
    /// concurrencia lo hacen) tiene que admitir Tecnología (4), Chofer (5) y Trámite y Archivo (6),
    /// igual que 20261127_RolTramiteArchivo.sql.
    /// </summary>
    [Fact]
    public void ElModeloAdmiteLosSeisPerfiles()
    {
        // Construir el modelo no abre conexión: corre sin SQL Server.
        using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options);

        var check = db.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model.FindEntityType(typeof(Domain.Entities.PerfilPosicion))!
            .GetCheckConstraints().Single(x => x.ModelName == "CK_PerfilPosicion_Perfil");

        Assert.Equal("Perfil IN (1, 2, 3, 4, 5, 6)", check.Sql);
    }

    private static SistemaEnviosDbContext Contexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>().UseSqlServer(Cadena).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);
}
