using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Lee de ParametrosSistema los días laborables y el interruptor (con el valor de
/// <see cref="ParametrosSistemaPorOmision"/> si falta la fila) y de dbo.DiasFeriados los feriados.
/// </summary>
public sealed class CalendarioLaboralService(SistemaEnviosDbContext db, IMemoryCache cache) : ICalendarioLaboralService
{
    private const string Clave = "calendario-laboral";
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(1);
    private static readonly IReadOnlySet<DateOnly> SinFeriados = new HashSet<DateOnly>();

    public async Task<CalendarioLaboral> ObtenerAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(Clave, out CalendarioLaboral? recordado) && recordado is not null) return recordado;

        var valores = await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == ParametrosSistemaCodigos.DiasLaborables || x.Codigo == ParametrosSistemaCodigos.AlertasSoloTiempoLaboral)
            .ToDictionaryAsync(x => x.Codigo, x => x.Valor, ct);
        var activo = valores.GetValueOrDefault(ParametrosSistemaCodigos.AlertasSoloTiempoLaboral,
            ParametrosSistemaPorOmision.AlertasSoloTiempoLaboral) == 1;
        var dias = valores.GetValueOrDefault(ParametrosSistemaCodigos.DiasLaborables, ParametrosSistemaPorOmision.DiasLaborables);
        // Apagado no se leen los feriados: no cuentan, y así un despliegue sin el script (sin la
        // tabla ni el interruptor) sigue funcionando con tiempo de reloj.
        var feriados = activo
            ? (await db.DiasFeriados.AsNoTracking().Select(x => x.Fecha).ToListAsync(ct)).ToHashSet()
            : SinFeriados;

        var calendario = new CalendarioLaboral(activo, dias, feriados);
        cache.Set(Clave, calendario, Vigencia);
        return calendario;
    }

    public void Invalidar() => cache.Remove(Clave);
}
