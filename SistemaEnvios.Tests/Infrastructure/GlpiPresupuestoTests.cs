using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Integrations.Glpi;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Infrastructure;

/// <summary>
/// Con GLPI colgado (acepta la conexión y nunca contesta), la consulta corta en la espera
/// configurada en Configuración → GLPI y responde con el mensaje genérico, en vez de dejar que el
/// navegador abandone primero y muestre un error sin explicación.
/// </summary>
public sealed class GlpiPresupuestoTests
{
    [Fact]
    public async Task GlpiColgado_CortaEnLaEsperaConfiguradaConMensajeClaro()
    {
        var cliente = Cliente(espera: 2);
        var reloj = Stopwatch.StartNew();

        var r = await cliente.ObtenerTicketAsync(123);

        reloj.Stop();
        Assert.Equal(ErrorType.ExternalService, r.ErrorType);
        Assert.Equal(MensajesGlpi.NoResponde, r.Error);
        Assert.Contains("comuníquese con Tecnología", r.Error);
        Assert.InRange(reloj.Elapsed.TotalSeconds, 1.5, 5);
    }

    [Fact]
    public async Task GlpiColgado_ElEquipoTambienCortaEnLaEspera()
    {
        var cliente = Cliente(espera: 2);
        var reloj = Stopwatch.StartNew();

        var r = await cliente.ObtenerEquipoAsync("Computer", 7);

        reloj.Stop();
        Assert.Equal(MensajesGlpi.NoResponde, r.Error);
        Assert.InRange(reloj.Elapsed.TotalSeconds, 1.5, 5);
    }

    [Fact]
    public void CadaIntento_EsLaMitadDeLaEspera_ParaQueQuepaElReintento()
    {
        var tiempos = new TiemposGlpi(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(30));

        Assert.Equal(TimeSpan.FromSeconds(5.5), tiempos.Intento);
        Assert.True(tiempos.Intento * 2 < tiempos.Espera);
    }

    [Fact]
    public async Task LosTiempos_SeLeenDeLaBase_YSinFilaSeUsanLosDeSiempre()
    {
        var db = EscenarioCustodia.CrearContexto();
        var servicios = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 6, 12, 0, 0));
        var lector = new TiemposGlpiDesdeLaBase(servicios.GetRequiredService<IServiceScopeFactory>(), reloj,
            NullLogger<TiemposGlpiDesdeLaBase>.Instance);

        Assert.Equal(TiemposGlpi.PorOmision, await lector.ObtenerAsync());

        db.ParametrosSistema.AddRange(
            Parametro(ParametrosSistemaCodigos.SegEsperaGlpi, 8),
            Parametro(ParametrosSistemaCodigos.SegPausaGlpi, 120));
        await db.SaveChangesAsync();
        reloj.Avanzar(TimeSpan.FromMinutes(1));

        var leidos = await lector.ObtenerAsync();
        Assert.Equal((TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(120)), (leidos.Espera, leidos.Pausa));
        Assert.Equal(leidos, lector.Vigentes);
    }

    [Fact]
    public async Task ElRegistroReal_ArmaLaResilienciaConTiemposDeConfiguracion_YRespondeClaro()
    {
        // El registro completo de la API (AddGlpi), contra un GLPI que no existe: si la estrategia
        // de reintentos con tiempos dinámicos estuviera mal armada, fallaría aquí al construirla.
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Glpi:BaseUrl"] = "http://127.0.0.1:1/apirest.php",
                ["Glpi:AppToken"] = "a",
                ["Glpi:Username"] = "u",
                ["Glpi:Password"] = "p"
            }).Build();
        var servicios = new ServiceCollection().AddLogging();
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddGlpi(configuracion);
        servicios.AddSingleton<ITiemposGlpi>(new TiemposGlpiFijos(
            new TiemposGlpi(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10))));
        await using var proveedor = servicios.BuildServiceProvider();
        using var ambito = proveedor.CreateScope();
        var glpi = ambito.ServiceProvider.GetRequiredService<SistemaEnvios.Application.Interfaces.Services.Integraciones.IGlpiClient>();

        var reloj = Stopwatch.StartNew();
        var r = await glpi.ObtenerTicketAsync(123);

        Assert.Equal(MensajesGlpi.NoResponde, r.Error);
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(6), $"Tardó {reloj.Elapsed}.");
    }

    /// <summary>
    /// Con GLPI caído, la primera consulta espera su tope y las siguientes tienen que fallar al
    /// instante (el corte de circuito). Antes el corte pedía 3 intentos fallidos y una consulta solo
    /// alcanza a registrar 2 (intento y reintento) antes de agotar su tiempo: no se abría nunca, y
    /// "Buscar equipo", "Agregar" y "Guardar" esperaban cada uno el tope completo (~34 s en total).
    /// </summary>
    [Fact]
    public async Task GlpiCaido_TrasUnaConsultaFallida_LaSiguienteFallaAlInstante()
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Glpi:BaseUrl"] = "http://glpi-colgado/apirest.php",
                ["Glpi:AppToken"] = "a",
                ["Glpi:Username"] = "u",
                ["Glpi:Password"] = "p"
            }).Build();
        var servicios = new ServiceCollection().AddLogging();
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddGlpi(configuracion);
        servicios.AddSingleton<ITiemposGlpi>(new TiemposGlpiFijos(
            new TiemposGlpi(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(30))));
        // El registro real, pero contra un GLPI que acepta y nunca contesta.
        servicios.AddHttpClient(GlpiSessionProvider.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new NuncaContesta());
        servicios.AddHttpClient<SistemaEnvios.Application.Interfaces.Services.Integraciones.IGlpiClient, GlpiClient>()
            .ConfigurePrimaryHttpMessageHandler(() => new NuncaContesta());
        await using var proveedor = servicios.BuildServiceProvider();

        async Task<TimeSpan> ConsultarAsync(int ticket)
        {
            using var ambito = proveedor.CreateScope();
            var glpi = ambito.ServiceProvider.GetRequiredService<SistemaEnvios.Application.Interfaces.Services.Integraciones.IGlpiClient>();
            var reloj = Stopwatch.StartNew();
            var r = await glpi.ObtenerTicketAsync(ticket);
            Assert.Equal(MensajesGlpi.NoResponde, r.Error);
            return reloj.Elapsed;
        }

        await ConsultarAsync(101);
        var segunda = await ConsultarAsync(102);

        Assert.True(segunda < TimeSpan.FromSeconds(1), $"La segunda consulta tardó {segunda}: el corte no se abrió.");
    }

    private static ParametroSistema Parametro(string codigo, int valor) =>
        new() { Codigo = codigo, Valor = valor, Unidad = "segundos", Minimo = 1, Maximo = 600, Descripcion = codigo };

    private static GlpiClient Cliente(int espera)
    {
        var opciones = Options.Create(new GlpiOptions
        {
            BaseUrl = "http://glpi-colgado/apirest.php/",
            AppToken = "token-de-prueba",
            Username = "usuario",
            Password = "clave"
        });
        var servicios = new ServiceCollection();
        servicios.AddHttpClient(GlpiSessionProvider.HttpClientName, http =>
            {
                http.BaseAddress = opciones.Value.BaseUriNormalizada();
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new NuncaContesta());
        var fabrica = servicios.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        var sesion = new GlpiSessionProvider(fabrica, opciones, NullLogger<GlpiSessionProvider>.Instance);
        return new GlpiClient(fabrica.CreateClient(GlpiSessionProvider.HttpClientName), sesion,
            new MemoryCache(new MemoryCacheOptions()), NullLogger<GlpiClient>.Instance,
            new TiemposGlpiFijos(new TiemposGlpi(TimeSpan.FromSeconds(espera), TimeSpan.FromSeconds(30))));
    }

    /// <summary>GLPI que recibe la petición y se queda callado hasta que lo cancelen.</summary>
    private sealed class NuncaContesta : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException("No debería llegar aquí.");
        }
    }
}
