using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Api.Infrastructure;

/// <summary>
/// Llama a <see cref="ProcesadorAlertasCustodia"/> cada MIN_INTERVALO_REVISION_ALERTAS minutos
/// (leído en cada ciclo). Toda la lógica vive en el procesador; aquí solo el ciclo.
/// </summary>
/// <remarks>
/// Se registra solo si Custodia:AlertasHabilitadas no es false: con varias réplicas del API basta
/// con que una revise. Si dos revisan a la vez, el RowVersion evita alertas duplicadas.
/// </remarks>
public sealed class AlertasCustodiaWorker(
    IServiceScopeFactory ambitos,
    TimeProvider reloj,
    ILogger<AlertasCustodiaWorker> log) : BackgroundService
{
    /// <summary>Si no se puede leer el parámetro (base caída), se reintenta con este intervalo.</summary>
    private static readonly TimeSpan IntervaloPorDefecto = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var intervalo = IntervaloPorDefecto;
            try
            {
                await using var ambito = ambitos.CreateAsyncScope();
                var procesador = ambito.ServiceProvider.GetRequiredService<ProcesadorAlertasCustodia>();
                var r = await procesador.RevisarAsync(ct);
                if (r.HuboActividad)
                    log.LogInformation(
                        "Custodia: {Escaneo} alertas de escaneo, {Vencidos} QR vencidos, {Recepcion} alertas de recepción, {SinRecoger} envíos sin recoger, {TrasladoDemorado} traslados demorados, {SedeSinConfirmar} entregas en la sede sin confirmar, {TecnologiaSinConfirmar} entregas en Tecnología sin confirmar, {Errores} errores.",
                        r.AlertasEscaneo, r.QrVencidos, r.AlertasRecepcion, r.AlertasSinRecoger, r.AlertasTrasladoDemorado,
                        r.AlertasSedeSinConfirmar, r.AlertasTecnologiaSinConfirmar, r.Errores);
                var minutos = await ambito.ServiceProvider.GetRequiredService<IParametrosSistemaService>()
                    .ObtenerValorAsync(ParametrosSistemaCodigos.MinIntervaloRevisionAlertas, ct);
                intervalo = TimeSpan.FromMinutes(minutos);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Un ciclo fallido no apaga la revisión: el siguiente lo intenta de nuevo.
                log.LogError(ex, "Falló la revisión de alertas de custodia.");
            }

            try
            {
                await Task.Delay(intervalo, reloj, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
