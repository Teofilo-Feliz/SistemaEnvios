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
/// api/transportacion/recepcion-sede: la bandeja y la confirmación exigen transportes.confirmar (el
/// servicio exige además el perfil Transportación o Global). Abrir el lote por QR o por código solo
/// exige sesión: el controlador comprueba el permiso para registrar el intento de quien no lo
/// tiene. Liberar es del superadministrador (parametros.administrar). La política se comprueba como
/// lo hace el middleware: atributo en la acción + IAuthorizationService.
/// </summary>
public sealed class RecepcionSedeControllerTests
{
    private static readonly Dictionary<string, string[]> Esperadas = new()
    {
        ["GET api/transportacion/recepcion-sede/pendientes"] = [PermissionNames.TransportesConfirmar],
        ["GET api/transportacion/recepcion-sede/lote/{token:guid}"] = [],
        ["GET api/transportacion/recepcion-sede/codigo/{codigo}"] = [],
        ["POST api/transportacion/recepcion-sede/"] = [PermissionNames.TransportesConfirmar],
        ["POST api/transportacion/recepcion-sede/envio/{envioId:int}/liberar"] = [PermissionNames.ParametrosAdministrar]
    };

    [Fact]
    public async Task Controller_PoliticaPorEndpoint()
    {
        var acciones = Acciones();
        Assert.Equal(Esperadas.Keys.Order(), acciones.Select(x => x.Ruta).Order());

        await using var provider = Proveedor();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var chofer = Usuario(PermissionNames.TransportesChofer);
        var consulta = Usuario(PermissionNames.EnviosConsultar, PermissionNames.TramiteTraslado);
        var transportacion = Usuario(PermissionNames.TransportesConfirmar);

        foreach (var (ruta, politicas) in acciones.Where(x => Esperadas[x.Ruta].Contains(PermissionNames.TransportesConfirmar)))
        {
            Assert.Equal([PermissionNames.TransportesConfirmar], politicas);
            Assert.False((await autorizacion.AuthorizeAsync(chofer, null, politicas[0])).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(consulta, null, politicas[0])).Succeeded, ruta);
            Assert.True((await autorizacion.AuthorizeAsync(transportacion, null, politicas[0])).Succeeded, ruta);
        }
        foreach (var (ruta, politicas) in acciones)
            Assert.Equal(Esperadas[ruta], politicas);
    }

    /// <summary>
    /// Abrir el lote solo exige sesión: así quien no tiene transportes.confirmar llega al
    /// controlador y su intento queda registrado.
    /// </summary>
    [Theory]
    [InlineData(nameof(RecepcionSedeController.LotePorToken))]
    [InlineData(nameof(RecepcionSedeController.LotePorCodigo))]
    public void LotePorToken_RutaSoloAutenticada(string accion)
    {
        var metodo = typeof(RecepcionSedeController).GetMethod(accion)!;

        var autorizar = Assert.Single(metodo.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Null(autorizar.Policy);
        Assert.Null(autorizar.Roles);
        Assert.NotNull(metodo.GetCustomAttribute<AutenticacionSuficienteAttribute>());
        Assert.Empty(typeof(RecepcionSedeController).GetCustomAttributes<AuthorizeAttribute>());
    }

    [Fact]
    public async Task LotePorToken_SinPermiso_403YRegistra()
    {
        var espia = new ServicioEspia();
        await using var provider = Proveedor();
        var token = Guid.NewGuid();

        var sinPermiso = Controlador(espia, provider, Usuario(PermissionNames.TramiteTraslado));
        var porToken = await sinPermiso.LotePorToken(token, CancellationToken.None);
        var porCodigo = await sinPermiso.LotePorCodigo("ABC123", CancellationToken.None);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(porToken).StatusCode);
        Assert.Equal("Solo Transportación puede recibir lo que entrega el chofer en la sede.",
            Assert.IsType<ProblemDetails>(((ObjectResult)porToken).Value).Detail);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(porCodigo).StatusCode);
        Assert.Equal(new List<(Guid?, string?)> { (token, null), (null, "ABC123") }, espia.Intentos);
        Assert.Equal("10.0.0.7", espia.Dispositivo!.Ip);
        Assert.Equal(0, espia.Aperturas);

        // Con el permiso no se registra nada: se abre (y el servicio decide).
        var conPermiso = Controlador(espia, provider, Usuario(PermissionNames.TransportesConfirmar));
        await conPermiso.LotePorToken(token, CancellationToken.None);
        await conPermiso.LotePorCodigo("ABC123", CancellationToken.None);
        Assert.Equal(2, espia.Intentos.Count);
        Assert.Equal(2, espia.Aperturas);
    }

    [Fact]
    public async Task LiberarPorEnvio_RutaConPoliticaParametrosAdministrar()
    {
        var metodo = typeof(RecepcionSedeController).GetMethod(nameof(RecepcionSedeController.LiberarPorEnvio))!;
        Assert.Equal("envio/{envioId:int}/liberar", Assert.IsType<HttpPostAttribute>(metodo.GetCustomAttribute<HttpMethodAttribute>()).Template);
        Assert.Equal(PermissionNames.ParametrosAdministrar, Assert.Single(metodo.GetCustomAttributes<AuthorizeAttribute>()).Policy);

        await using var provider = Proveedor();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        Assert.False((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.TransportesConfirmar), null, PermissionNames.ParametrosAdministrar)).Succeeded);
        Assert.True((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.ParametrosAdministrar), null, PermissionNames.ParametrosAdministrar)).Succeeded);

        var espia = new ServicioEspia();
        var r = await Controlador(espia, provider, Usuario(PermissionNames.ParametrosAdministrar)).LiberarPorEnvio(42, CancellationToken.None);
        Assert.IsType<NoContentResult>(r);
        Assert.Equal(42, espia.Liberado);
    }

    [Fact]
    public async Task Recibir_ArmaElDispositivoYTraduceElError()
    {
        var espia = new ServicioEspia();
        await using var provider = Proveedor();
        var controlador = Controlador(espia, provider, Usuario(PermissionNames.TransportesConfirmar));

        var ok = await controlador.Recibir(new RecibirEnSedeRequest(), CancellationToken.None);
        espia.Fallo = Result<RecibirEnSedeResponse>.Failure("No puedes confirmar una entrega tuya.", ErrorType.Forbidden);
        var prohibido = await controlador.Recibir(new RecibirEnSedeRequest(), CancellationToken.None);

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal("10.0.0.7", espia.Dispositivo!.Ip);
        Assert.Equal("Firefox", espia.Dispositivo.Dispositivo);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
    }

    private static ServiceProvider Proveedor()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        return services.BuildServiceProvider();
    }

    private static RecepcionSedeController Controlador(IRecepcionSedeService servicio, IServiceProvider provider, ClaimsPrincipal usuario)
    {
        var http = new DefaultHttpContext { User = usuario };
        http.Request.Headers.UserAgent = "Firefox";
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.7");
        return new RecepcionSedeController(servicio, provider.GetRequiredService<IAuthorizationService>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            ProblemDetailsFactory = new ProblemDetailsSimple()
        };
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

    private sealed class ServicioEspia : IRecepcionSedeService
    {
        public DatosDispositivo? Dispositivo { get; private set; }
        public Result<RecibirEnSedeResponse>? Fallo { get; set; }
        public List<(Guid? Token, string? Codigo)> Intentos { get; } = [];
        public int Aperturas { get; private set; }
        public int? Liberado { get; private set; }

        public Task<Result<PendientesSedeResponse>> ObtenerPendientesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesSedeResponse>.Success(new PendientesSedeResponse([], [])));

        public Task<Result<LoteSedeResponse>> ObtenerLotePorTokenAsync(Guid token, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Aperturas++;
            return Task.FromResult(Result<LoteSedeResponse>.Failure("No hay una entrega pendiente con ese QR.", ErrorType.NotFound));
        }

        public Task<Result<LoteSedeResponse>> ObtenerLotePorCodigoAsync(string codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Aperturas++;
            return Task.FromResult(Result<LoteSedeResponse>.Failure("No hay una entrega pendiente con ese código.", ErrorType.NotFound));
        }

        public Task<Result> RegistrarIntentoNoAutorizadoAsync(Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Intentos.Add((token, codigo));
            Dispositivo = dispositivo;
            return Task.FromResult(Result.Failure("Solo Transportación puede recibir lo que entrega el chofer en la sede.", ErrorType.Forbidden));
        }

        public Task<Result> LiberarPorEnvioAsync(int envioId, CancellationToken ct = default)
        {
            Liberado = envioId;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<RecibirEnSedeResponse>> RecibirAsync(RecibirEnSedeRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Fallo ?? Result<RecibirEnSedeResponse>.Success(new RecibirEnSedeResponse(["ENV-1"])));
        }
    }
}
