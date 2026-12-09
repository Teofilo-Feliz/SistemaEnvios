using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using SistemaEnvios.Api.Controllers.Envios;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Tests.Api;

public sealed class ControllerSecurityTests
{
    private static readonly IReadOnlySet<string> DefinedPermissions = typeof(PermissionNames)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(x => x.IsLiteral && x.FieldType == typeof(string))
        .Select(x => (string)x.GetRawConstantValue()!)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Permisos que a propósito NO tienen política de autorización: no autorizan una acción, sino
    /// que amplían el alcance. Ningún endpoint los exige; los lee AlcanceEnvios al resolver el
    /// perfil.
    ///
    /// Lista corta y decidida a mano, igual que la de <see cref="SoloElPerfilOmiteLaPolitica"/>:
    /// si aparece otro permiso aquí, hay que justificarlo.
    /// </summary>
    private static readonly IReadOnlySet<string> SinPoliticaAProposito =
        new HashSet<string>(StringComparer.Ordinal) { PermissionNames.AlcanceGlobal };

    /// <summary>Lo que un [Authorize(Policy)] puede nombrar: un permiso o una política compuesta.</summary>
    private static readonly IReadOnlySet<string> PoliticasConocidas = DefinedPermissions
        .Except(SinPoliticaAProposito)
        .Concat(PoliticasCompuestas.Permisos.Keys)
        .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void TodasLasAcciones_ExigenUnaPoliticaConocida()
    {
        var controllerTypes = typeof(EnviosController).Assembly.GetTypes()
            .Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

        foreach (var controllerType in controllerTypes)
        {
            var controllerPolicies = controllerType.GetCustomAttributes<AuthorizeAttribute>()
                .Select(x => x.Policy);
            var actions = controllerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(x => x.GetCustomAttributes<HttpMethodAttribute>().Any());

            foreach (var action in actions)
            {
                if (controllerType.GetCustomAttribute<AllowAnonymousAttribute>() is not null ||
                    action.GetCustomAttribute<AllowAnonymousAttribute>() is not null ||
                    action.GetCustomAttribute<AutenticacionSuficienteAttribute>() is not null)
                    continue;

                var policies = controllerPolicies
                    .Concat(action.GetCustomAttributes<AuthorizeAttribute>().Select(x => x.Policy))
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToArray();

                Assert.True(policies.Length > 0, $"{controllerType.Name}.{action.Name} no exige una política.");
                Assert.All(policies, policy => Assert.Contains(policy!, PoliticasConocidas));
            }
        }
    }

    /// <summary>
    /// La excepción a "toda acción exige una política" tiene que seguir siendo una lista corta
    /// y decidida a mano. Si aparece otra acción marcada, esta prueba obliga a justificarla.
    /// </summary>
    [Fact]
    public void SoloElPerfilOmiteLaPolitica()
    {
        var marcadas = typeof(EnviosController).Assembly.GetTypes()
            .Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x))
            .SelectMany(x => x.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(x => x.GetCustomAttribute<AutenticacionSuficienteAttribute>() is not null)
            .Select(x => $"{x.DeclaringType!.Name}.{x.Name}")
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        // Perfil: "quién soy". Reglas de operación: los límites que toda pantalla necesita para avisar
        // antes de enviar (el chofer y Trámite no tienen envios.consultar); solo lectura.
        // Nombres de los estados: la base es la única fuente de las etiquetas, también para el chofer
        // y Trámite; solo lectura de textos de la operación.
        // Abrir el lote del chofer en la sede o en la filial y el de Trámite en Tecnología (QR de un solo uso): quien
        // no tiene transportes.confirmar (o recepciones.gestionar)
        // tiene que llegar al controlador para que su intento quede registrado; el controlador
        // comprueba el permiso y responde 403 igual que antes.
        Assert.Equal(
        [
            "EstadosEnvioController.Nombres",
            "PerfilController.Obtener",
            "RecepcionFilialController.LotePorCodigo",
            "RecepcionFilialController.LotePorToken",
            "RecepcionSedeController.LotePorCodigo",
            "RecepcionSedeController.LotePorToken",
            "RecepcionTramiteController.LotePorCodigo",
            "RecepcionTramiteController.LotePorToken",
            "ReglasOperacionController.Obtener"
        ], marcadas);
    }

    [Fact]
    public async Task TodosLosPermisos_EstanRegistradosComoPoliticas()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var policyProvider = provider.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var permission in DefinedPermissions.Except(SinPoliticaAProposito))
            Assert.NotNull(await policyProvider.GetPolicyAsync(permission));
        foreach (var politica in PoliticasCompuestas.Permisos.Keys)
            Assert.NotNull(await policyProvider.GetPolicyAsync(politica));
    }

    /// <summary>
    /// Una política compuesta no puede llamarse como un permiso: AddPolicy la pisaría o quedaría
    /// pisada, y el endpoint exigiría otra cosa que la que dice el atributo.
    /// </summary>
    [Fact]
    public void LasPoliticasCompuestas_NoColisionanConPermisos()
    {
        foreach (var (politica, permisos) in PoliticasCompuestas.Permisos)
        {
            Assert.DoesNotContain(politica, DefinedPermissions);
            Assert.NotEmpty(permisos);
            Assert.All(permisos, p => Assert.Contains(p, DefinedPermissions.Except(SinPoliticaAProposito)));
        }
    }

    /// <summary>
    /// Y al revés: el permiso de alcance NO debe tener política. Si alguien se la agrega, un
    /// endpoint podría exigirlo como si fuera un permiso de acción, y entonces "alcance.global"
    /// significaría dos cosas distintas según dónde se mire.
    /// </summary>
    [Fact]
    public async Task ElPermisoDeAlcanceNoEsUnaPolitica()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var policyProvider = provider.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var permiso in SinPoliticaAProposito)
            Assert.Null(await policyProvider.GetPolicyAsync(permiso));
    }

    /// <summary>
    /// Las rutas del inventario: las de escritura las gobierna Tecnología (equipos.gestionar);
    /// el historial de asignación se ve con el mismo permiso que la ficha.
    /// </summary>
    [Theory]
    [InlineData("POST", "asignar", PermissionNames.EquiposGestionar)]
    [InlineData("POST", "{equipoId:int}/quitar-de-filial", PermissionNames.EquiposGestionar)]
    [InlineData("POST", "{equipoId:int}/dar-de-baja", PermissionNames.EquiposGestionar)]
    [InlineData("GET", "{equipoId:int}/asignaciones", PermissionNames.EnviosConsultar)]
    public void RutasDeInventario_ExigenSuPermiso(string metodo, string plantilla, string permiso)
    {
        var acciones = typeof(SistemaEnvios.Api.Controllers.Equipos.EquiposController)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .Any(a => a.HttpMethods.Contains(metodo) && a.Template == plantilla))
            .ToArray();

        var accion = Assert.Single(acciones);
        var politicas = accion.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).ToArray();
        Assert.Equal([permiso], politicas);
    }

    [Fact]
    public async Task Politica_AceptaSoloElPermisoSolicitadoDelToken()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("permissions", $"{PermissionNames.EnviosConsultar},{PermissionNames.EnviosCrear}")],
            "Prueba"));

        var consulta = await authorization.AuthorizeAsync(user, null, PermissionNames.EnviosConsultar);
        var administracion = await authorization.AuthorizeAsync(user, null, PermissionNames.CatalogosAdministrar);

        Assert.True(consulta.Succeeded);
        Assert.False(administracion.Succeeded);
    }
}
