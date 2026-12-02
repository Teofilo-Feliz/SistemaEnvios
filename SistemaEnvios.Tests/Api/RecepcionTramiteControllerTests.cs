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
/// api/tecnologia/recepcion-tramite: la bandeja y la confirmación exigen recepciones.gestionar (el
/// servicio exige además el perfil Tecnología o Global). Abrir el lote por QR o por código solo
/// exige sesión: el controlador comprueba el permiso para registrar el intento de quien no lo
/// tiene (QR de un solo uso). La política se comprueba como lo hace el middleware: atributo en la
/// acción + IAuthorizationService.
/// </summary>
public sealed class RecepcionTramiteControllerTests
{
    private static readonly Dictionary<string, string[]> Esperadas = new()
    {
        ["GET api/tecnologia/recepcion-tramite/pendientes"] = [PermissionNames.RecepcionesGestionar],
        ["GET api/tecnologia/recepcion-tramite/lote/{token:guid}"] = [],
        ["GET api/tecnologia/recepcion-tramite/codigo/{codigo}"] = [],
        ["POST api/tecnologia/recepcion-tramite/"] = [PermissionNames.RecepcionesGestionar]
    };

    [Fact]
    public async Task Controller_PoliticaPorEndpoint()
    {
        var acciones = Acciones();
        Assert.Equal(Esperadas.Keys.Order(), acciones.Select(x => x.Ruta).Order());

        await using var provider = Proveedor();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var tramite = Usuario(PermissionNames.TramiteTraslado, PermissionNames.EnviosConsultar);
        var transportacion = Usuario(PermissionNames.TransportesConfirmar);
        var tecnologia = Usuario(PermissionNames.RecepcionesGestionar);

        foreach (var (ruta, politicas) in acciones.Where(x => Esperadas[x.Ruta].Length > 0))
        {
            Assert.Equal([PermissionNames.RecepcionesGestionar], politicas);
            Assert.False((await autorizacion.AuthorizeAsync(tramite, null, politicas[0])).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(transportacion, null, politicas[0])).Succeeded, ruta);
            Assert.True((await autorizacion.AuthorizeAsync(tecnologia, null, politicas[0])).Succeeded, ruta);
        }
        foreach (var (ruta, politicas) in acciones)
            Assert.Equal(Esperadas[ruta], politicas);
    }

    /// <summary>
    /// Abrir el lote solo exige sesión: así quien no tiene recepciones.gestionar llega al
    /// controlador y su intento queda registrado.
    /// </summary>
    [Theory]
    [InlineData(nameof(RecepcionTramiteController.LotePorToken))]
    [InlineData(nameof(RecepcionTramiteController.LotePorCodigo))]
    public void LotePorToken_RutaSoloAutenticada(string accion)
    {
        var metodo = typeof(RecepcionTramiteController).GetMethod(accion)!;

        var autorizar = Assert.Single(metodo.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Null(autorizar.Policy);
        Assert.Null(autorizar.Roles);
        Assert.NotNull(metodo.GetCustomAttribute<AutenticacionSuficienteAttribute>());
        Assert.Empty(typeof(RecepcionTramiteController).GetCustomAttributes<AuthorizeAttribute>());
    }

    [Fact]
    public async Task LotePorToken_SinPermiso_403YRegistra()
    {
        var espia = new ServicioEspia();
        await using var provider = Proveedor();
        var token = Guid.NewGuid();

        var sinPermiso = Controlador(espia, provider, Usuario(PermissionNames.TransportesConfirmar));
        var porToken = await sinPermiso.LotePorToken(token, CancellationToken.None);
        var porCodigo = await sinPermiso.LotePorCodigo("ABC123", CancellationToken.None);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(porToken).StatusCode);
        Assert.Equal("Solo Tecnología puede recibir lo que entrega Trámite y Archivo.",
            Assert.IsType<ProblemDetails>(((ObjectResult)porToken).Value).Detail);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(porCodigo).StatusCode);
        Assert.Equal(new List<(Guid?, string?)> { (token, null), (null, "ABC123") }, espia.Intentos);
        Assert.Equal("10.0.0.8", espia.Dispositivo!.Ip);
        Assert.Equal(0, espia.Aperturas);

        // Con el permiso no se registra nada: se abre (y el servicio decide), con el dispositivo.
        var conPermiso = Controlador(espia, provider, Usuario(PermissionNames.RecepcionesGestionar));
        await conPermiso.LotePorToken(token, CancellationToken.None);
        await conPermiso.LotePorCodigo("ABC123", CancellationToken.None);
        Assert.Equal(2, espia.Intentos.Count);
        Assert.Equal(2, espia.Aperturas);
        Assert.Equal("Safari", espia.Dispositivo.Dispositivo);
    }

    [Fact]
    public async Task Recibir_ArmaElDispositivoYTraduceElError()
    {
        var espia = new ServicioEspia();
        await using var provider = Proveedor();
        var controlador = Controlador(espia, provider, Usuario(PermissionNames.RecepcionesGestionar));

        var ok = await controlador.Recibir(new RecibirDeTramiteRequest(), CancellationToken.None);
        espia.Fallo = Result<RecibirDeTramiteResponse>.Failure("No puedes confirmar una entrega tuya.", ErrorType.Forbidden);
        var prohibido = await controlador.Recibir(new RecibirDeTramiteRequest(), CancellationToken.None);

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal("10.0.0.8", espia.Dispositivo!.Ip);
        Assert.Equal("Safari", espia.Dispositivo.Dispositivo);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
    }

    private static ServiceProvider Proveedor()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        return services.BuildServiceProvider();
    }

    private static RecepcionTramiteController Controlador(IRecepcionTramiteService servicio, IServiceProvider provider, ClaimsPrincipal usuario)
    {
        var http = new DefaultHttpContext { User = usuario };
        http.Request.Headers.UserAgent = "Safari";
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.8");
        return new RecepcionTramiteController(servicio, provider.GetRequiredService<IAuthorizationService>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            ProblemDetailsFactory = new ProblemDetailsSimple()
        };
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
                // Toda acción pide al menos sesión.
                Assert.NotEmpty(x.GetCustomAttributes<AuthorizeAttribute>());
                var verbo = x.GetCustomAttribute<HttpMethodAttribute>()!;
                var politicas = deClase.Concat(x.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy))
                    .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).Distinct().ToArray();
                // Solo abrir el lote omite la política (lo marca AutenticacionSuficiente).
                Assert.Equal(politicas.Length == 0, x.GetCustomAttribute<AutenticacionSuficienteAttribute>() is not null);
                return ($"{verbo.HttpMethods.Single()} {prefijo}/{verbo.Template}", politicas);
            })
            .ToList();
    }

    private static ClaimsPrincipal Usuario(params string[] permisos) =>
        new(new ClaimsIdentity([new Claim("permissions", string.Join(',', permisos))], "Prueba"));

    /// <summary>Lo mínimo para que controller.Problem funcione fuera del pipeline.</summary>
    private sealed class ProblemDetailsSimple : Microsoft.AspNetCore.Mvc.Infrastructure.ProblemDetailsFactory
    {
        public override ProblemDetails CreateProblemDetails(HttpContext httpContext, int? statusCode = null, string? title = null,
            string? type = null, string? detail = null, string? instance = null) =>
            new() { Status = statusCode, Title = title, Type = type, Detail = detail, Instance = instance };

        public override ValidationProblemDetails CreateValidationProblemDetails(HttpContext httpContext,
            Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelStateDictionary, int? statusCode = null,
            string? title = null, string? type = null, string? detail = null, string? instance = null) =>
            new(modelStateDictionary) { Status = statusCode, Title = title, Type = type, Detail = detail, Instance = instance };
    }

    private sealed class ServicioEspia : IRecepcionTramiteService
    {
        public DatosDispositivo? Dispositivo { get; private set; }
        public Result<RecibirDeTramiteResponse>? Fallo { get; set; }
        public List<(Guid? Token, string? Codigo)> Intentos { get; } = [];
        public int Aperturas { get; private set; }

        public Task<Result<PendientesTramiteRecepcionResponse>> ObtenerPendientesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesTramiteRecepcionResponse>.Success(new PendientesTramiteRecepcionResponse([], [])));

        public Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorTokenAsync(Guid token, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Aperturas++;
            Dispositivo = dispositivo;
            return Task.FromResult(Result<LoteTramiteRecepcionResponse>.Failure("No hay ninguna entrega por confirmar con ese código.", ErrorType.NotFound));
        }

        public Task<Result<LoteTramiteRecepcionResponse>> ObtenerLotePorCodigoAsync(string codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Aperturas++;
            Dispositivo = dispositivo;
            return Task.FromResult(Result<LoteTramiteRecepcionResponse>.Failure("No hay ninguna entrega por confirmar con ese código.", ErrorType.NotFound));
        }

        public Task<Result> RegistrarIntentoNoAutorizadoAsync(Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Intentos.Add((token, codigo));
            Dispositivo = dispositivo;
            return Task.FromResult(Result.Failure("Solo Tecnología puede recibir lo que entrega Trámite y Archivo.", ErrorType.Forbidden));
        }

        public Task<Result<RecibirDeTramiteResponse>> RecibirAsync(RecibirDeTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Fallo ?? Result<RecibirDeTramiteResponse>.Success(new RecibirDeTramiteResponse(["ENV-1"])));
        }
    }
}
