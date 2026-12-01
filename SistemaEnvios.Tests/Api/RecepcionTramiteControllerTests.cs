using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using SistemaEnvios.Api.Controllers.Custodia;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Tests.Api;

/// <summary>
/// api/tecnologia/recepcion-tramite: todo exige recepciones.gestionar (el servicio exige además el
/// perfil Tecnología o Global). La política se comprueba como lo hace el middleware: atributo en
/// la acción + IAuthorizationService.
/// </summary>
public sealed class RecepcionTramiteControllerTests
{
    private static readonly string[] Esperadas =
    [
        "GET api/tecnologia/recepcion-tramite/pendientes",
        "GET api/tecnologia/recepcion-tramite/lote/{token:guid}",
        "GET api/tecnologia/recepcion-tramite/codigo/{codigo}",
        "POST api/tecnologia/recepcion-tramite/"
    ];

    [Fact]
    public async Task Controller_PoliticaPorEndpoint()
    {
        var acciones = Acciones();
        Assert.Equal(Esperadas.Order(), acciones.Select(x => x.Ruta).Order());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var tramite = Usuario(PermissionNames.TramiteTraslado, PermissionNames.EnviosConsultar);
        var transportacion = Usuario(PermissionNames.TransportesConfirmar);
        var tecnologia = Usuario(PermissionNames.RecepcionesGestionar);

        foreach (var (ruta, politicas) in acciones)
        {
            Assert.Equal([PermissionNames.RecepcionesGestionar], politicas);
            Assert.False((await autorizacion.AuthorizeAsync(tramite, null, politicas[0])).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(transportacion, null, politicas[0])).Succeeded, ruta);
            Assert.True((await autorizacion.AuthorizeAsync(tecnologia, null, politicas[0])).Succeeded, ruta);
        }
    }

    [Fact]
    public async Task Recibir_ArmaElDispositivoYTraduceElError()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);

        var ok = await controlador.Recibir(new RecibirDeTramiteRequest(), CancellationToken.None);
        espia.Fallo = Result<RecibirDeTramiteResponse>.Failure("No puedes confirmar una entrega tuya.", ErrorType.Forbidden);
        var prohibido = await controlador.Recibir(new RecibirDeTramiteRequest(), CancellationToken.None);

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal("10.0.0.8", espia.Dispositivo!.Ip);
        Assert.Equal("Safari", espia.Dispositivo.Dispositivo);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
    }

    private static RecepcionTramiteController Controlador(IRecepcionTramiteService servicio)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.UserAgent = "Safari";
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.8");
        return new RecepcionTramiteController(servicio) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static List<(string Ruta, string[] Politicas)> Acciones()
    {
        var tipo = typeof(RecepcionTramiteController);
        var prefijo = tipo.GetCustomAttribute<RouteAttribute>()!.Template;
        var deClase = tipo.GetCustomAttributes<AuthorizeAttribute>().Select(x => x.Policy);
        Assert.Null(tipo.GetCustomAttribute<AllowAnonymousAttribute>());
        return tipo.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(x => x.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Select(x =>
            {
                Assert.Null(x.GetCustomAttribute<AllowAnonymousAttribute>());
                Assert.Null(x.GetCustomAttribute<AutenticacionSuficienteAttribute>());
                var verbo = x.GetCustomAttribute<HttpMethodAttribute>()!;
                var politicas = deClase.Concat(x.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy))
                    .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).Distinct().ToArray();
                return ($"{verbo.HttpMethods.Single()} {prefijo}/{verbo.Template}", politicas);
            })
            .ToList();
    }

    private static ClaimsPrincipal Usuario(params string[] permisos) =>
        new(new ClaimsIdentity([new Claim("permissions", string.Join(',', permisos))], "Prueba"));

    private sealed class ServicioEspia : IRecepcionTramiteService
    {
        public DatosDispositivo? Dispositivo { get; private set; }
        public Result<RecibirDeTramiteResponse>? Fallo { get; set; }

        public Task<Result<PendientesTramiteRecepcionResponse>> ObtenerPendientesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesTramiteRecepcionResponse>.Success(new PendientesTramiteRecepcionResponse([], [])));

        public Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorTokenAsync(Guid token, CancellationToken ct = default) =>
            Task.FromResult(Result<LoteTramiteRecepcionResponse>.Failure("No hay ninguna entrega por confirmar con ese código.", ErrorType.NotFound));

        public Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorCodigoAsync(string codigo, CancellationToken ct = default) =>
            Task.FromResult(Result<LoteTramiteRecepcionResponse>.Failure("No hay ninguna entrega por confirmar con ese código.", ErrorType.NotFound));

        public Task<Result<RecibirDeTramiteResponse>> RecibirAsync(RecibirDeTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Fallo ?? Result<RecibirDeTramiteResponse>.Success(new RecibirDeTramiteResponse(["ENV-1"])));
        }
    }
}
