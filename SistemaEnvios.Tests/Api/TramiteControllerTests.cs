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
/// api/tramite: recoger y entregar exigen tramite.traslado; renovar el código, tramite.traslado o
/// parametros.administrar (superadministrador); consultar (pendientes, historial), tramite.traslado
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
        "POST api/tramite/entrega/{token:guid}/renovar",
        "POST api/tramite/entrega/envio/{envioId:int}/renovar",
        "GET api/tramite/entrega/estado",
        "GET api/tramite/historial",
        "GET api/tramite/historial/usuarios"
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

        // El superadministrador: parametros.administrar (más lo de Global), sin tramite.traslado.
        var superAdmin = Usuario(PermissionNames.ParametrosAdministrar, PermissionNames.EnviosConsultar);
        var soloParametros = Usuario(PermissionNames.ParametrosAdministrar);

        foreach (var (ruta, politicas) in acciones)
        {
            // Las consultas admiten también envios.consultar (Global supervisa; el servicio deja
            // fuera a los demás perfiles). Renovar el código admite también parametros.administrar
            // (el superadministrador refresca el de cualquiera). Recoger y entregar exigen
            // tramite.traslado. Ninguna AllowAnonymous.
            // El estado del QR (sondeo de quien entrega) va con renovar: lo usan los mismos.
            var esEstado = ruta == "GET api/tramite/entrega/estado";
            var esConsulta = ruta.StartsWith("GET ", StringComparison.Ordinal) && !esEstado;
            var esRenovar = ruta.EndsWith("/renovar", StringComparison.Ordinal) || esEstado;
            var esperada = esConsulta ? PoliticasCompuestas.TramiteConsulta
                : esRenovar ? PoliticasCompuestas.TramiteRenovar
                : PermissionNames.TramiteTraslado;
            Assert.Equal([esperada], politicas);
            foreach (var politica in politicas)
            {
                Assert.False((await autorizacion.AuthorizeAsync(chofer, null, politica)).Succeeded, ruta);
                Assert.Equal(esConsulta, (await autorizacion.AuthorizeAsync(consulta, null, politica)).Succeeded);
                Assert.True((await autorizacion.AuthorizeAsync(tramite, null, politica)).Succeeded, ruta);
                Assert.Equal(esConsulta || esRenovar, (await autorizacion.AuthorizeAsync(superAdmin, null, politica)).Succeeded);
                Assert.Equal(esRenovar, (await autorizacion.AuthorizeAsync(soloParametros, null, politica)).Succeeded);
            }
        }
    }

    /// <summary>
    /// Renovar: basta tramite.traslado o parametros.administrar; envios.consultar solo no alcanza.
    /// Recoger, entregar y entregar en nombre de siguen exigiendo tramite.traslado.
    /// </summary>
    [Fact]
    public async Task Politica_Renovar_TramiteOParametros()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var acciones = Acciones().ToDictionary(x => x.Ruta, x => x.Politicas);

        foreach (var ruta in new[] { "POST api/tramite/entrega/{token:guid}/renovar", "POST api/tramite/entrega/envio/{envioId:int}/renovar" })
        {
            var politica = Assert.Single(acciones[ruta]);
            Assert.Equal(PoliticasCompuestas.TramiteRenovar, politica);
            Assert.True((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.ParametrosAdministrar), null, politica)).Succeeded, ruta);
            Assert.True((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.TramiteTraslado), null, politica)).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.EnviosConsultar), null, politica)).Succeeded, ruta);
        }
        foreach (var ruta in new[] { "POST api/tramite/recoger", "POST api/tramite/entregar", "POST api/tramite/entregar-en-nombre" })
        {
            var politica = Assert.Single(acciones[ruta]);
            Assert.Equal(PermissionNames.TramiteTraslado, politica);
            Assert.False((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.ParametrosAdministrar), null, politica)).Succeeded, ruta);
            Assert.False((await autorizacion.AuthorizeAsync(Usuario(PermissionNames.EnviosConsultar), null, politica)).Succeeded, ruta);
        }
    }

    [Fact]
    public async Task Controller_ErrorDelServicio_SeTraduceAHttp()
    {
        var controlador = Controlador(new ServicioEspia());

        var prohibido = await controlador.Entregar(new EntregarTramiteRequest { EnvioIds = [1] }, CancellationToken.None);
        var enNombre = await controlador.EntregarEnNombre(new EntregarEnNombreRequest { EnvioId = 1, Motivo = "x" }, CancellationToken.None);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(prohibido).StatusCode);
        // "En nombre de" también devuelve el token y el código para mostrar el QR.
        Assert.IsType<EntregaTramiteResponse>(Assert.IsType<OkObjectResult>(enNombre).Value);
    }

    [Fact]
    public async Task Controller_Renovar_PasaElTokenYElEnvio()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);
        var token = Guid.NewGuid();

        var porToken = await controlador.RenovarEntrega(token, ct: CancellationToken.None);
        var porEnvio = await controlador.RenovarEntregaPorEnvio(42, ct: CancellationToken.None);

        Assert.Equal(token, espia.TokenRenovado);
        Assert.Equal(42, espia.EnvioRenovado);
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ObjectResult>(porToken).StatusCode);
        Assert.IsType<OkObjectResult>(porEnvio);
    }

    [Fact]
    public async Task Estado_RutaConPoliticaTramiteRenovar()
    {
        var metodo = typeof(TramiteController).GetMethod(nameof(TramiteController.EstadoEntrega))!;
        Assert.Equal("entrega/estado", Assert.IsType<HttpGetAttribute>(metodo.GetCustomAttribute<HttpMethodAttribute>()).Template);
        Assert.Equal(PoliticasCompuestas.TramiteRenovar, Assert.Single(metodo.GetCustomAttributes<AuthorizeAttribute>()).Policy);

        var espia = new ServicioEspia();
        var controlador = Controlador(espia);
        var token = Guid.NewGuid();
        var ok = await controlador.EstadoEntrega("3, 1,2", token, CancellationToken.None);
        var invalida = await controlador.EstadoEntrega("1,x", ct: CancellationToken.None);

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal([3, 1, 2], espia.EstadoPedido);
        // El token del panel llega al servicio, para saber si su código fue reemplazado.
        Assert.Equal(token, espia.TokenEstado);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ObjectResult>(invalida).StatusCode);
    }

    [Fact]
    public async Task Controller_Renovar_PasaLiberar()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);
        var token = Guid.NewGuid();

        await controlador.RenovarEntrega(token, liberar: true, CancellationToken.None);
        Assert.True(espia.Liberar);
        await controlador.RenovarEntrega(token, ct: CancellationToken.None);
        Assert.False(espia.Liberar);
    }

    [Fact]
    public async Task Controller_RenovarPorEnvio_PasaLiberarYMantieneLaPolitica()
    {
        // El superadministrador libera por envío el lote ajeno que ve sin token.
        var metodo = typeof(TramiteController).GetMethod(nameof(TramiteController.RenovarEntregaPorEnvio))!;
        Assert.Equal(PoliticasCompuestas.TramiteRenovar, Assert.Single(metodo.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);

        await controlador.RenovarEntregaPorEnvio(7, liberar: true, CancellationToken.None);
        Assert.Equal((7, true), (espia.EnvioRenovado, espia.Liberar));
        await controlador.RenovarEntregaPorEnvio(8, ct: CancellationToken.None);
        Assert.Equal((8, false), (espia.EnvioRenovado, espia.Liberar));
    }

    [Fact]
    public async Task Controller_ArmaElDispositivoYPasaLasFechas()
    {
        var espia = new ServicioEspia();
        var controlador = Controlador(espia);

        await controlador.Recoger(new RecogerRequest(), CancellationToken.None);
        await controlador.Historial(null, new DateOnly(2026, 11, 27), null, CancellationToken.None);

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
        public Guid? TokenRenovado { get; private set; }
        public int? EnvioRenovado { get; private set; }
        public bool? Liberar { get; private set; }
        public IReadOnlyList<int>? EstadoPedido { get; private set; }
        public Guid? TokenEstado { get; private set; }

        private static EntregaTramiteResponse Respuesta() => new(1, ["ENV-1"], Guid.NewGuid(), "ABC234", DateTime.UtcNow);

        public Task<Result<PendientesTramiteResponse>> ObtenerPendientesAsync(Guid? usuarioFiltro = null, CancellationToken ct = default) =>
            Task.FromResult(Result<PendientesTramiteResponse>.Success(new PendientesTramiteResponse([], [], [], [])));

        public Task<Result<RecogerResponse>> RecogerAsync(RecogerRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
        {
            Dispositivo = dispositivo;
            return Task.FromResult(Result<RecogerResponse>.Success(new RecogerResponse([])));
        }

        public Task<Result<EntregaTramiteResponse>> EntregarAsync(EntregarTramiteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default) =>
            Task.FromResult(Result<EntregaTramiteResponse>.Failure("Solo Trámite y Archivo puede entregar.", ErrorType.Forbidden));

        public Task<Result<EntregaTramiteResponse>> EntregarEnNombreAsync(EntregarEnNombreRequest request, DatosDispositivo dispositivo, CancellationToken ct = default) =>
            Task.FromResult(Result<EntregaTramiteResponse>.Success(Respuesta()));

        public Task<Result<EntregaTramiteResponse>> RenovarEntregaAsync(Guid token, bool liberar, CancellationToken ct = default)
        {
            TokenRenovado = token;
            Liberar = liberar;
            return Task.FromResult(Result<EntregaTramiteResponse>.Failure("Esta entrega ya no está por confirmar.", ErrorType.NotFound));
        }

        public Task<Result<EntregaTramiteResponse>> RenovarEntregaPorEnvioAsync(int envioId, bool liberar = false, CancellationToken ct = default)
        {
            EnvioRenovado = envioId;
            Liberar = liberar;
            return Task.FromResult(Result<EntregaTramiteResponse>.Success(Respuesta()));
        }

        public Task<Result<EstadoEntregaQrResponse>> EstadoEntregaAsync(IReadOnlyList<int> envioIds, Guid? token = null, CancellationToken ct = default)
        {
            EstadoPedido = envioIds;
            TokenEstado = token;
            return Task.FromResult(Result<EstadoEntregaQrResponse>.Success(
                new EstadoEntregaQrResponse(SistemaEnvios.Domain.Enums.EstadoEntregaQrEnum.Esperando, null, null, null, null)));
        }

        public Task<Result<HistorialTramiteResponse>> ObtenerHistorialAsync(
            DateOnly? desde, DateOnly? hasta, Guid? usuarioId = null, CancellationToken ct = default)
        {
            Rango = (desde, hasta);
            return Task.FromResult(Result<HistorialTramiteResponse>.Success(new HistorialTramiteResponse([])));
        }

        public Task<Result<IReadOnlyList<UsuarioDelHistorialTramite>>> ListarUsuariosDelHistorialAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<IReadOnlyList<UsuarioDelHistorialTramite>>.Success([]));
    }
}
