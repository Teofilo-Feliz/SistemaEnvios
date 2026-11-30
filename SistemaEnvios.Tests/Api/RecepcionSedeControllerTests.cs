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
/// api/transportacion/recepcion-sede: todo exige transportes.confirmar (el servicio exige además
/// el perfil Transportación o Global). La política se comprueba como lo hace el middleware:
/// atributo en la acción + IAuthorizationService.
/// </summary>
public sealed class RecepcionSedeControllerTests
{
    private static readonly string[] Esperadas =
    [
        "GET api/transportacion/recepcion-sede/pendientes",
        "GET api/transportacion/recepcion-sede/lote/{token:guid}",
        "GET api/transportacion/recepcion-sede/codigo/{codigo}",
        "POST api/transportacion/recepcion-sede/"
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
        var chofer = Usuario(PermissionNames.TransportesChofer);
        var consulta = Usuario(PermissionNames.EnviosConsultar, PermissionNames.TramiteTraslado);
        var transportacion = Usuario(PermissionNames.TransportesConfirmar);

        foreach (var (ruta, politicas) in acciones)
        {
            Assert.Equal([PermissionNames.TransportesConfirmar], politicas);
            Assert.False((await autorizacion.AuthorizeAsync(chofer, null, politicas[0])).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(consulta, null, politicas[0])).Succeeded, ruta);
            Assert.True((await autorizacion.AuthorizeAsync(transportacion, null, politicas[0])).Succeeded, ruta);
        }
    }

    [Fact]
    public async Task Recibir_ArmaElDispositivoYTraduceElError()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);

        var ok = await controlador.Recibir(new RecibirEnSedeRequest(), CancellationToken.None);
        espia.Fallo = Result<RecibirEnSedeResponse>.Failure("No puedes confirmar una entrega tuya.", ErrorType.Forbidden);
        var prohibido = await controlador.Recibir(new RecibirEnSedeRequest(), CancellationToken.None);

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal("10.0.0.7", espia.Dispositivo!.Ip);
        Assert.Equal("Firefox", espia.Dispositivo.Dispositivo);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
    }

    private static RecepcionSedeController Controlador(IRecepcionSedeService servicio)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.UserAgent = "Firefox";
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.7");
        return new RecepcionSedeController(servicio) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static List<(string Ruta, string[] Politicas)> Acciones()
    {
        var tipo = typeof(RecepcionSedeController);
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

    private sealed class ServicioEspia : IRecepcionSedeService
    {
        public DatosDispositivo? Dispositivo { get; private set; }
        public Result<RecibirEnSedeResponse>? Fallo { get; set; }

        public Task<Result<PendientesSedeResponse>> ObtenerPendientesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesSedeResponse>.Success(new PendientesSedeResponse([], [])));

        public Task<Result<LoteSedeResponse>> ObtenerLotePorTokenAsync(Guid token, CancellationToken ct = default) =>
            Task.FromResult(Result<LoteSedeResponse>.Failure("No hay una entrega pendiente con ese QR.", ErrorType.NotFound));

        public Task<Result<LoteSedeResponse>> ObtenerLotePorCodigoAsync(string codigo, CancellationToken ct = default) =>
            Task.FromResult(Result<LoteSedeResponse>.Failure("No hay una entrega pendiente con ese código.", ErrorType.NotFound));

        public Task<Result<RecibirEnSedeResponse>> RecibirAsync(RecibirEnSedeRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Fallo ?? Result<RecibirEnSedeResponse>.Success(new RecibirEnSedeResponse(["ENV-1"])));
        }
    }
}
