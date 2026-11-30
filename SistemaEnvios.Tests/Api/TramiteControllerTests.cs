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
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Tests.Api;

/// <summary>
/// api/tramite: operar exige tramite.traslado; consultar (pendientes, historial), tramite.traslado
/// o envios.consultar. Sin servidor de pruebas en este proyecto, la
/// política se comprueba como lo hace el middleware: atributo en la acción + IAuthorizationService.
/// </summary>
public sealed class TramiteControllerTests
{
    private static readonly string[] Esperadas =
    [
        "GET api/tramite/pendientes",
        "POST api/tramite/recoger",
        "POST api/tramite/entregar",
        "POST api/tramite/entregar-en-nombre",
        "GET api/tramite/historial"
    ];

    [Fact]
    public async Task Controller_SinPermiso_403()
    {
        var acciones = Acciones();
        Assert.Equal(Esperadas.Order(), acciones.Select(x => x.Ruta).Order());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var chofer = Usuario(PermissionNames.TransportesChofer);
        var consulta = Usuario(PermissionNames.EnviosConsultar, PermissionNames.TransportesChofer);
        var tramite = Usuario(PermissionNames.TramiteTraslado);

        foreach (var (ruta, politicas) in acciones)
        {
            // Las consultas admiten también envios.consultar (Global supervisa; el servicio deja
            // fuera a los demás perfiles). Operar exige tramite.traslado. Ninguna AllowAnonymous.
            var esConsulta = ruta.StartsWith("GET ", StringComparison.Ordinal);
            Assert.Equal([esConsulta ? PoliticasCompuestas.TramiteConsulta : PermissionNames.TramiteTraslado], politicas);
            foreach (var politica in politicas)
            {
                Assert.False((await autorizacion.AuthorizeAsync(chofer, null, politica)).Succeeded, ruta);
                Assert.Equal(esConsulta, (await autorizacion.AuthorizeAsync(consulta, null, politica)).Succeeded);
                Assert.True((await autorizacion.AuthorizeAsync(tramite, null, politica)).Succeeded, ruta);
            }
        }
    }

    [Fact]
    public async Task Controller_ErrorDelServicio_SeTraduceAHttp()
    {
        var controlador = Controlador(new ServicioEspia());

        var prohibido = await controlador.Entregar(new EntregarTramiteRequest { EnvioIds = [1] }, CancellationToken.None);
        var enNombre = await controlador.EntregarEnNombre(new EntregarEnNombreRequest { EnvioId = 1, Motivo = "x" }, CancellationToken.None);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
        Assert.IsType<NoContentResult>(enNombre);
    }

    [Fact]
    public async Task Controller_ArmaElDispositivoYPasaLasFechas()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);

        await controlador.Recoger(new RecogerRequest(), CancellationToken.None);
        await controlador.Historial(null, new DateOnly(2026, 11, 27), CancellationToken.None);

        Assert.Equal("10.0.0.7", espia.Dispositivo!.Ip);
        Assert.Equal("Firefox", espia.Dispositivo.Dispositivo);
        Assert.Equal((null, new DateOnly(2026, 11, 27)), espia.Rango);
    }

    private static TramiteController Controlador(ITramiteService servicio)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.UserAgent = "Firefox";
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.7");
        return new TramiteController(servicio) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static List<(string Ruta, string[] Politicas)> Acciones()
    {
        var tipo = typeof(TramiteController);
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

    private sealed class ServicioEspia : ITramiteService
    {
        public DatosDispositivo? Dispositivo { get; private set; }
        public (DateOnly? Desde, DateOnly? Hasta) Rango { get; private set; }

        public Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesTramiteResponse>.Success(new PendientesTramiteResponse([], [], [])));

        public Task<Result<RecogerResponse>> RecogerAsync(RecogerRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Result<RecogerResponse>.Success(new RecogerResponse([], [])));
        }

        public Task<Result<EntregaLoteResponse>> EntregarAsync(EntregarTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default) =>
            Task.FromResult(Result<EntregaLoteResponse>.Failure("Solo Trámite y Archivo puede entregar.", ErrorType.Forbidden));

        public Task<Result> EntregarEnNombreAsync(EntregarEnNombreRequest request, DatosDispositivo dispositivo, CancellationToken ct = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
        {
            Rango = (desde, hasta);
            return Task.FromResult(Result<HistorialTramiteResponse>.Success(new HistorialTramiteResponse([])));
        }
    }
}
