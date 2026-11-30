using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SistemaEnvios.Api.Controllers.Notificaciones;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Tests.Api;

/// <summary>
/// La campana (api/notificaciones/mias) admite envios.consultar o tramite.traslado: Trámite y
/// Archivo lee sus avisos sin recibir el permiso de consultar envíos. El listado general de
/// Tecnología (api/notificaciones) sigue exigiendo envios.consultar.
/// Como en TramiteControllerTests: atributo de la acción + IAuthorizationService.
/// </summary>
public sealed class NotificacionesControllerSecurityTests
{
    [Fact]
    public async Task SoloTramite_PuedeLeerSusAvisos_PeroNoElListadoGeneral()
    {
        var tramite = Usuario(PermissionNames.TramiteTraslado);

        Assert.True(await Autorizado(tramite, nameof(NotificacionesController.Mias)));
        Assert.False(await Autorizado(tramite, nameof(NotificacionesController.Listar)));
    }

    [Fact]
    public async Task ConConsultarEnvios_SigueComoAntes()
    {
        var consulta = Usuario(PermissionNames.EnviosConsultar);

        Assert.True(await Autorizado(consulta, nameof(NotificacionesController.Mias)));
        Assert.True(await Autorizado(consulta, nameof(NotificacionesController.Listar)));
    }

    [Fact]
    public async Task SinNingunoDeLosDos_NoLeeNada()
    {
        var chofer = Usuario(PermissionNames.TransportesChofer);

        Assert.False(await Autorizado(chofer, nameof(NotificacionesController.Mias)));
        Assert.False(await Autorizado(chofer, nameof(NotificacionesController.Listar)));
    }

    [Fact]
    public void LasPoliticasDeclaradas_SonLasAcordadas()
    {
        Assert.Equal([PoliticasCompuestas.NotificacionesPropias], Politicas(nameof(NotificacionesController.Mias)));
        Assert.Equal([PermissionNames.EnviosConsultar], Politicas(nameof(NotificacionesController.Listar)));
    }

    private static string[] Politicas(string accion) =>
        typeof(NotificacionesController).GetMethod(accion)!
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(x => x.Policy!)
            .ToArray();

    private static async Task<bool> Autorizado(ClaimsPrincipal usuario, string accion)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();

        foreach (var politica in Politicas(accion))
            if (!(await autorizacion.AuthorizeAsync(usuario, null, politica)).Succeeded)
                return false;
        return true;
    }

    private static ClaimsPrincipal Usuario(params string[] permisos) =>
        new(new ClaimsIdentity([new Claim("permissions", string.Join(",", permisos))], "Prueba"));
}
