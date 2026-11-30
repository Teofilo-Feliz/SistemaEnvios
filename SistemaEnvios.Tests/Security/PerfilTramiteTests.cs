using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Security;

/// <summary>
/// Trámite y Archivo lleva los equipos de Transportación a Tecnología. Su alcance va entre el de
/// la filial y el del chofer: darle el rol a quien ya tenía otro nunca le quita alcance, y a un
/// chofer no le resta nada tenerlo.
/// </summary>
public sealed class PerfilTramiteTests
{
    [Fact]
    public void PerfilTramite_PrecedenciaEntreFilialYChofer()
    {
        Assert.Equal(PerfilAlcance.Filial, new[] { PerfilAlcance.Filial, PerfilAlcance.TramiteArchivo }.DeMayorAlcance());
        Assert.Equal(PerfilAlcance.TramiteArchivo, new[] { PerfilAlcance.TramiteArchivo, PerfilAlcance.Chofer }.DeMayorAlcance());
        Assert.Equal(PerfilAlcance.TramiteArchivo, new[] { PerfilAlcance.Chofer, PerfilAlcance.TramiteArchivo }.DeMayorAlcance());
    }

    [Fact]
    public void PerfilTramite_NoEsTecnologia() => Assert.False(PerfilAlcance.TramiteArchivo.EsTecnologia());

    [Fact]
    public void PerfilTramite_ValeSeisYSeLlamaTramiteArchivo()
    {
        Assert.Equal(6, (int)PerfilAlcance.TramiteArchivo);
        // Es el nombre que devuelve /api/perfil y que el frontend compara.
        Assert.Equal("TramiteArchivo", PerfilAlcance.TramiteArchivo.ToString());
    }

    [Fact]
    public void PermisoTraslado_TieneSuNombre() =>
        Assert.Equal("tramite.traslado", PermissionNames.TramiteTraslado);

    [Fact]
    public void EtapasTramite_NoSeMezclanConTransportacionNiConElOrigen()
    {
        Assert.Equal(
            [EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia],
            EstadoEnvioCodigos.EtapasTramite);
        Assert.DoesNotContain(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EtapasTransportacion);
        Assert.DoesNotContain(EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.EtapasTransportacion);
        Assert.DoesNotContain(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EquiposAunEnOrigen);
        Assert.DoesNotContain(EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.EquiposAunEnOrigen);
    }

    /// <summary>
    /// Una fila con Perfil = 6 en PerfilesPorPosicion se reconoce: antes de existir el valor en el
    /// enum, Enum.IsDefined la descartaba y el usuario caía al respaldo (Filial o SinAlcance).
    /// </summary>
    [Fact]
    public async Task RolMapeadoAlSeis_ResuelvePerfilTramite()
    {
        await using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "Tramite y Archivo", Perfil = 6 });
        await db.SaveChangesAsync();
        var usuario = FakeUserContext.ConRoles(Guid.NewGuid(), "Auxiliar de Archivo", 30, "Tramite y Archivo");

        Assert.Equal(PerfilAlcance.TramiteArchivo, await AlcanceDePrueba.Crear(db, usuario).ResolverPerfilAsync());
    }
}
