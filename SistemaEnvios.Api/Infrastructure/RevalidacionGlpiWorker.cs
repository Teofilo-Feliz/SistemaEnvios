using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Api.Infrastructure;

/// <summary>
/// Llama a <see cref="ProcesadorRevalidacionGlpi"/> cada MIN_INTERVALO_REVALIDACION_GLPI minutos
/// (leído en cada ciclo, así que un cambio en Configuración aplica sin reiniciar). Toda la lógica
/// vive en el procesador; aquí solo el ciclo.
/// </summary>
/// <remarks>
/// Se registra solo si Glpi:RevalidacionHabilitada no es false: con varias réplicas del API basta
/// con que una revise. Si dos revisan a la vez, el RowVersion evita trabajo duplicado.
/// </remarks>
public sealed class RevalidacionGlpiWorker(
    IServiceScopeFactory ambitos,
    TimeProvider reloj,
    ILogger<RevalidacionGlpiWorker> log) : BackgroundService
{
    /// <summary>Si no se puede leer el parámetro (base caída o script sin ejecutar).</summary>
    private static readonly TimeSpan IntervaloPorDefecto = TimeSpan.FromMinutes(30);

    /// <summary>Espera al arrancar, para no competir con el inicio de la API.</summary>
    private static readonly TimeSpan EsperaInicial = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!await EsperarAsync(EsperaInicial, ct)) return;
        while (!ct.IsCancellationRequested)
        {
            var intervalo = IntervaloPorDefecto;
            try
            {
                await using var ambito = ambitos.CreateAsyncScope();
                var r = await ambito.ServiceProvider.GetRequiredService<ProcesadorRevalidacionGlpi>().RevisarAsync(ct);
                if (r.HuboActividad)
                    log.LogInformation(
                        "Revalidación GLPI: {Validados} validados, {Rechazados} rechazados, aviso de regreso: {Aviso}.",
                        r.Validados, r.Rechazados, r.AvisoGlpiResponde);
                var minutos = await ambito.ServiceProvider.GetRequiredService<IParametrosSistemaService>()
                    .ObtenerValorAsync(ParametrosSistemaCodigos.MinIntervaloRevalidacionGlpi, ct);
                intervalo = TimeSpan.FromMinutes(minutos);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Un ciclo fallido no apaga el proceso: el siguiente lo intenta de nuevo.
                log.LogError(ex, "Falló la revalidación automática de tickets con GLPI.");
            }

            if (!await EsperarAsync(intervalo, ct)) return;
        }
    }

    private async Task<bool> EsperarAsync(TimeSpan espera, CancellationToken ct)
    {
        try
        {
            await Task.Delay(espera, reloj, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
