using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Envios;

/// <summary>
/// El semáforo de <see cref="SemaforoEtapa"/> con lo que necesita ya leído: los tiempos de cada
/// estado y el calendario laboral. Lo usan la lista y el detalle de envíos, el tablero, Envíos en
/// ruta y los pendientes de Trámite, cada uno con una sola consulta por llamada.
/// </summary>
/// <remarks>
/// Los tiempos se recuerdan un minuto en la caché compartida, como el calendario: todas esas
/// pantallas se actualizan solas cada pocos segundos y los tiempos casi nunca cambian. Al guardar,
/// TiemposEtapaService llama a <see cref="Invalidar"/> y el cambio vale desde la siguiente lectura.
/// </remarks>
/// <param name="reloj">La hora de la medida (TimeProvider.System en la API; uno fijo en las pruebas).</param>
public sealed class SemaforoEtapaService(
    SistemaEnviosDbContext db,
    ICalendarioLaboralService calendarioLaboral,
    IMemoryCache cache,
    TimeProvider reloj)
{
    private const string Clave = "tiempos-etapa";
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(1);

    /// <summary>El semáforo y las horas en la etapa de un envío.</summary>
    public sealed record Medida(string? Semaforo, int Horas);

    /// <summary>Todo el catálogo de estados (unas 30 filas), por id.</summary>
    internal async Task<IReadOnlyDictionary<int, SemaforoEtapa.Etapa>> EtapasAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(Clave, out IReadOnlyDictionary<int, SemaforoEtapa.Etapa>? recordadas) && recordadas is not null)
            return recordadas;
        IReadOnlyDictionary<int, SemaforoEtapa.Etapa> etapas = await db.EstadosEnvio.AsNoTracking()
            .ToDictionaryAsync(x => x.EstadoEnvioId,
                x => new SemaforoEtapa.Etapa(x.Codigo, x.EsFinal, x.HorasAtencion, x.HorasAtrasado), ct);
        cache.Set(Clave, etapas, Vigencia);
        return etapas;
    }

    /// <summary>Olvida los tiempos recordados; la siguiente lectura va a la base.</summary>
    public void Invalidar() => cache.Remove(Clave);

    /// <summary>
    /// La medida de cada envío, en una sola consulta (la última entrada a su estado actual). Los que
    /// están en un estado final o no tienen esa entrada en el historial no aparecen.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, Medida>> MedirAsync(IEnumerable<int> envioIds, CancellationToken ct)
    {
        var etapas = await EtapasAsync(ct);
        int[] ids = [.. envioIds.Distinct()];
        // Sin ningún estado con tiempos (el día del despliegue) no hay semáforo que mostrar, y las
        // horas solo salen junto a la etiqueta: no se consulta el historial, como en ContarAsync.
        if (ids.Length == 0 || !etapas.Values.Any(x => x.Medible)) return new Dictionary<int, Medida>();
        int[] finales = [.. etapas.Where(x => x.Value.EsFinal).Select(x => x.Key)];

        var entradas = await SemaforoEtapa.Entradas(db.Envios.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId) && !finales.Contains(x.EstadoEnvioId)))
            .ToListAsync(ct);
        var calendario = await calendarioLaboral.ObtenerAsync(ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var medidas = new Dictionary<int, Medida>();
        foreach (var e in entradas)
        {
            if (e.Entrada is not { } entrada || !etapas.TryGetValue(e.EstadoEnvioId, out var etapa)) continue;
            var (semaforo, horas) = SemaforoEtapa.Calcular(entrada, ahora, etapa.HorasAtencion, etapa.HorasAtrasado, calendario);
            medidas[e.EnvioId] = new Medida(semaforo, horas);
        }
        return medidas;
    }

    /// <inheritdoc cref="SemaforoEtapa.FiltroAtrasados"/>
    public async Task<Expression<Func<Envio, bool>>> FiltroAtrasadosAsync(CancellationToken ct) =>
        SemaforoEtapa.FiltroAtrasados(await EtapasAsync(ct), reloj.GetUtcNow().UtcDateTime, await calendarioLaboral.ObtenerAsync(ct));

    /// <inheritdoc cref="SemaforoEtapa.ContarAsync"/>
    public async Task<Dictionary<(string Codigo, int Direccion), (int Atencion, int Atrasados)>> ContarAsync(
        IQueryable<Envio> envios, CancellationToken ct) =>
        await SemaforoEtapa.ContarAsync(envios, await EtapasAsync(ct), reloj.GetUtcNow().UtcDateTime, await calendarioLaboral.ObtenerAsync(ct), ct);
}
