using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;

namespace SistemaEnvios.Infrastructure.Integrations.Glpi;

public static class GlpiServiceCollectionExtensions
{
    /// <summary>
    /// Techo de la petición HTTP. Holgado a propósito: quien corta por tiempo es la estrategia de
    /// resiliencia con los tiempos de Configuración (máximo 18 s). Si este fuera el más corto,
    /// mataría la petición antes de que el reintento llegara a ocurrir.
    /// </summary>
    private static readonly TimeSpan TechoHttp = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddGlpi(this IServiceCollection services, IConfiguration configuration)
    {
        var opciones = configuration.GetSection(GlpiOptions.Seccion).Get<GlpiOptions>() ?? new GlpiOptions();
        opciones.Validar();

        services.Configure<GlpiOptions>(configuration.GetSection(GlpiOptions.Seccion));
        // GlpiClient cachea las respuestas, así que la registra aquí y no da por hecho que el
        // anfitrión ya lo hizo: AddMemoryCache usa TryAdd, de modo que si Program.cs también la
        // llama no se duplica nada.
        services.AddMemoryCache();
        services.AddSingleton<GlpiSessionProvider>();
        services.AddSingleton<ITiemposGlpi, TiemposGlpiDesdeLaBase>();
        services.AddScoped<IValidadorTicketGlpi, ValidadorTicketGlpi>();
        services.AddScoped<EquipoDeTicketGlpi>();
        services.AddScoped<IEquipoDeTicketGlpi, EquipoDeTicketConInterruptor>();

        // El App-Token identifica a la aplicación y viaja en toda petición, incluida initSession;
        // el Session-Token identifica la sesión y lo pone cada llamada, porque cambia.
        void Configurar(HttpClient http)
        {
            http.BaseAddress = opciones.BaseUriNormalizada();
            http.DefaultRequestHeaders.TryAddWithoutValidation("App-Token", opciones.AppToken);
            http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
            http.Timeout = TechoHttp;
        }

        services.AddHttpClient<IGlpiClient, GlpiClient>(Configurar).AddResiliencia();
        services.AddHttpClient(GlpiSessionProvider.HttpClientName, Configurar).AddResiliencia();

        return services;
    }

    /// <summary>
    /// Reintentos y corte de circuito sobre Polly. Solo reintenta lo transitorio (5xx, 408, fallo
    /// de red): un 404 es una respuesta legítima —el item no existe— y repetirla sería gastar
    /// llamadas para obtener el mismo "no".
    /// </summary>
    /// <remarks>
    /// Pensado para que GLPI caído se note rápido y no deje a la persona esperando:
    /// - un solo reintento, con intentos de la mitad de la espera configurada;
    /// - los tiempos se leen en cada petición de <see cref="ITiemposGlpi"/> (Configuración → GLPI),
    ///   así que cambiarlos no exige reiniciar. Los valores fijos de abajo son solo los máximos que
    ///   la librería necesita para validar la configuración al arrancar;
    /// - el corte de circuito se abre con pocas llamadas: por omisión la librería exige 100 en la
    ///   ventana, y con el tráfico de las filiales nunca llegaba a abrirse. Abierto, cada consulta
    ///   falla al instante durante la pausa configurada en vez de esperar a GLPI.
    /// </remarks>
    private static void AddResiliencia(this IHttpClientBuilder builder) =>
        builder.AddStandardResilienceHandler().Configure((resiliencia, servicios) =>
        {
            var tiempos = servicios.GetRequiredService<ITiemposGlpi>();
            resiliencia.Retry.MaxRetryAttempts = 1;
            resiliencia.Retry.Delay = TimeSpan.FromMilliseconds(300);
            resiliencia.AttemptTimeout.Timeout = TimeSpan.FromSeconds(9);
            resiliencia.AttemptTimeout.TimeoutGenerator = _ => ValueTask.FromResult(tiempos.Vigentes.Intento);
            resiliencia.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(19);
            resiliencia.TotalRequestTimeout.TimeoutGenerator = _ => ValueTask.FromResult(tiempos.Vigentes.Espera);
            // 2 y no 3: una consulta a un GLPI caído solo alcanza a registrar dos fallos (intento y
            // reintento) antes de agotar su espera, así que con 3 el corte no se abría nunca y cada
            // consulta esperaba el tope completo. Medido el 27-11-2026 con GLPI inaccesible:
            // "Buscar equipo", "Agregar" y "Guardar" esperaban ~12 + 12 + 10 s.
            resiliencia.CircuitBreaker.MinimumThroughput = 2;
            resiliencia.CircuitBreaker.FailureRatio = 0.5;
            resiliencia.CircuitBreaker.BreakDuration = TiemposGlpi.PorOmision.Pausa;
            resiliencia.CircuitBreaker.BreakDurationGenerator = _ => ValueTask.FromResult(tiempos.Vigentes.Pausa);
            // La librería exige que la ventana de muestreo sea al menos el doble del intento.
            resiliencia.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });
}
