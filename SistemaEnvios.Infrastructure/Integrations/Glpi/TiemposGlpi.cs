using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Integrations.Glpi;

/// <summary>
/// Cuánto se espera a GLPI. Se configuran en Configuración → GLPI (ParametrosSistema), no en
/// appsettings: así el Global los ajusta sin desplegar.
/// </summary>
/// <param name="Espera">Tope total de una consulta: sesión, intento y reintento incluidos.</param>
/// <param name="Pausa">Tras varios fallos seguidos, cuánto se deja de consultar y se responde al instante.</param>
public sealed record TiemposGlpi(TimeSpan Espera, TimeSpan Pausa)
{
    public static readonly TiemposGlpi PorOmision = new(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(30));

    /// <summary>Un intento: la mitad de la espera (menos un respiro), para que quepan intento y reintento.</summary>
    public TimeSpan Intento => TimeSpan.FromSeconds(Math.Max(1, (Espera.TotalSeconds - 1) / 2));
}

/// <summary>Los tiempos vigentes de GLPI.</summary>
public interface ITiemposGlpi
{
    /// <summary>El último valor leído, sin ir a la base. Lo usa la estrategia de resiliencia en cada petición.</summary>
    TiemposGlpi Vigentes { get; }

    /// <summary>Relee la base si el valor tiene más de medio minuto. Lo llama el cliente antes de cada consulta.</summary>
    ValueTask<TiemposGlpi> ObtenerAsync(CancellationToken ct = default);
}

/// <summary>
/// Lee los tiempos de ParametrosSistema y los guarda medio minuto: un cambio en Configuración
/// aplica en menos de un minuto sin reiniciar, y consultar GLPI no suma una lectura a la base cada vez.
/// Singleton: la estrategia de resiliencia vive todo el proceso y necesita el valor sin esperar.
/// </summary>
public sealed class TiemposGlpiDesdeLaBase(
    IServiceScopeFactory ambitos,
    TimeProvider reloj,
    ILogger<TiemposGlpiDesdeLaBase> log) : ITiemposGlpi
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _leyendo = new(1, 1);
    private DateTimeOffset _leidoEn = DateTimeOffset.MinValue;
    private volatile TiemposGlpi _vigentes = TiemposGlpi.PorOmision;

    public TiemposGlpi Vigentes => _vigentes;

    public async ValueTask<TiemposGlpi> ObtenerAsync(CancellationToken ct = default)
    {
        if (reloj.GetUtcNow() - _leidoEn < Vigencia) return _vigentes;
        await _leyendo.WaitAsync(ct);
        try
        {
            if (reloj.GetUtcNow() - _leidoEn < Vigencia) return _vigentes;
            await using var ambito = ambitos.CreateAsyncScope();
            var db = ambito.ServiceProvider.GetRequiredService<SistemaEnviosDbContext>();
            var valores = await db.ParametrosSistema.AsNoTracking()
                .Where(x => x.Codigo == ParametrosSistemaCodigos.SegEsperaGlpi || x.Codigo == ParametrosSistemaCodigos.SegPausaGlpi)
                .ToDictionaryAsync(x => x.Codigo, x => x.Valor, ct);
            _vigentes = new TiemposGlpi(
                valores.TryGetValue(ParametrosSistemaCodigos.SegEsperaGlpi, out var espera)
                    ? TimeSpan.FromSeconds(espera) : TiemposGlpi.PorOmision.Espera,
                valores.TryGetValue(ParametrosSistemaCodigos.SegPausaGlpi, out var pausa)
                    ? TimeSpan.FromSeconds(pausa) : TiemposGlpi.PorOmision.Pausa);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin base no se cambian los tiempos: se siguen usando los últimos conocidos.
            log.LogWarning(ex, "No se pudieron leer los tiempos de GLPI; se usan los anteriores.");
        }
        finally
        {
            _leidoEn = reloj.GetUtcNow();
            _leyendo.Release();
        }
        return _vigentes;
    }
}

/// <summary>Tiempos fijos, para pruebas y para quien no tenga base.</summary>
public sealed class TiemposGlpiFijos(TiemposGlpi tiempos) : ITiemposGlpi
{
    public TiemposGlpi Vigentes => tiempos;
    public ValueTask<TiemposGlpi> ObtenerAsync(CancellationToken ct = default) => ValueTask.FromResult(tiempos);
}
