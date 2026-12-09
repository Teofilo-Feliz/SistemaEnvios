using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Services.Envios;

/// <summary>
/// Semáforo del tiempo objetivo por etapa (diseño §5): cuánto lleva el envío en su estado actual
/// comparado con la Atención y el Atrasado de ese estado.
/// </summary>
/// <remarks>
/// El tiempo cuenta desde la última entrada del envío a su estado actual (el último movimiento del
/// historial con ese estado: si volvió a él, empieza de nuevo) y, con el interruptor encendido, en
/// tiempo laboral (<see cref="TiempoLaboral"/>), igual que las alertas. Solo los estados no finales:
/// un envío cerrado no está atrasado en nada.
/// </remarks>
public static class SemaforoEtapa
{
    public const string Atencion = "ATENCION";
    public const string Atrasado = "ATRASADO";

    /// <summary>
    /// El semáforo y las horas enteras en la etapa. "Llegó a" cuenta: con Atrasado = 24, a las 24 h
    /// justas ya está atrasado, igual que el filtro <see cref="FiltroAtrasados"/> (entrada &lt;= límite).
    /// </summary>
    public static (string? Semaforo, int Horas) Calcular(
        DateTime entradaUtc, DateTime ahoraUtc, int? horasAtencion, int? horasAtrasado, CalendarioLaboral cal)
    {
        var transcurrido = TiempoLaboral.Transcurrido(entradaUtc, ahoraUtc, cal);
        var semaforo =
            horasAtrasado is { } atrasado && transcurrido >= TimeSpan.FromHours(atrasado) ? Atrasado
            : horasAtencion is { } atencion && transcurrido >= TimeSpan.FromHours(atencion) ? Atencion
            : null;
        return (semaforo, (int)transcurrido.TotalHours);
    }

    /// <summary>Lo que hace falta de cada estado para medirlo.</summary>
    internal sealed record Etapa(string Codigo, bool EsFinal, int? HorasAtencion, int? HorasAtrasado)
    {
        /// <summary>Lleva semáforo: no es final y tiene al menos uno de los dos tiempos.</summary>
        public bool Medible => !EsFinal && (HorasAtencion is not null || HorasAtrasado is not null);
    }

    /// <summary>La última entrada de cada envío a su estado actual. Null si el historial no la tiene.</summary>
    internal static IQueryable<EntradaEtapa> Entradas(IQueryable<Envio> envios) =>
        envios.Select(x => new EntradaEtapa(
            x.EnvioId,
            x.EstadoEnvioId,
            (int)x.Direccion,
            x.HistorialEstados.Where(h => h.EstadoEnvioId == x.EstadoEnvioId).Max(h => (DateTime?)h.Fecha)));

    internal sealed record EntradaEtapa(int EnvioId, int EstadoEnvioId, int Direccion, DateTime? Entrada);

    /// <summary>
    /// Los envíos atrasados, en SQL: por cada estado con Atrasado, su límite (ahora menos esas horas
    /// laborales) y "entró a ese estado en o antes del límite". Un OR por estado, cada uno con su
    /// subconsulta; son pocos estados. Sin estados con Atrasado, ninguno lo está.
    /// </summary>
    internal static Expression<Func<Envio, bool>> FiltroAtrasados(
        IReadOnlyDictionary<int, Etapa> etapas, DateTime ahoraUtc, CalendarioLaboral cal)
    {
        var x = Expression.Parameter(typeof(Envio), "x");
        Expression? cuerpo = null;
        foreach (var (estadoId, etapa) in etapas)
        {
            if (etapa.EsFinal || etapa.HorasAtrasado is not { } horas) continue;
            var limite = TiempoLaboral.RetrocederHorasLaborales(ahoraUtc, horas, cal);
            Expression<Func<Envio, bool>> uno = e => e.EstadoEnvioId == estadoId
                && e.HistorialEstados.Where(h => h.EstadoEnvioId == estadoId).Max(h => (DateTime?)h.Fecha) <= limite;
            var parte = new CambiarParametro(uno.Parameters[0], x).Visit(uno.Body);
            cuerpo = cuerpo is null ? parte : Expression.OrElse(cuerpo, parte);
        }
        return Expression.Lambda<Func<Envio, bool>>(cuerpo ?? Expression.Constant(false), x);
    }

    /// <summary>
    /// Cuántos están en atención y cuántos atrasados, por estado y dirección (las tarjetas del
    /// tablero). Sin ningún estado medible no consulta nada: el día del despliegue todo está vacío.
    /// </summary>
    /// <remarks>
    /// Trae a memoria (envío, estado, entrada) de los envíos en estados medibles y calcula aquí,
    /// porque el tiempo laboral no se traduce a SQL. Hoy los envíos activos son cientos, no miles;
    /// si crecieran, se cambiaría por un conteo con un límite por estado como el de
    /// <see cref="FiltroAtrasados"/>.
    /// </remarks>
    internal static async Task<Dictionary<(string Codigo, int Direccion), (int Atencion, int Atrasados)>> ContarAsync(
        IQueryable<Envio> envios, IReadOnlyDictionary<int, Etapa> etapas, DateTime ahoraUtc, CalendarioLaboral cal,
        CancellationToken ct)
    {
        var conteos = new Dictionary<(string, int), (int Atencion, int Atrasados)>();
        int[] medibles = [.. etapas.Where(x => x.Value.Medible).Select(x => x.Key)];
        if (medibles.Length == 0) return conteos;

        var entradas = await Entradas(envios.Where(x => medibles.Contains(x.EstadoEnvioId))).ToListAsync(ct);
        foreach (var e in entradas)
        {
            if (e.Entrada is not { } entrada) continue;
            var etapa = etapas[e.EstadoEnvioId];
            var (semaforo, _) = Calcular(entrada, ahoraUtc, etapa.HorasAtencion, etapa.HorasAtrasado, cal);
            if (semaforo is null) continue;
            var clave = (etapa.Codigo, e.Direccion);
            var (atencion, atrasados) = conteos.GetValueOrDefault(clave);
            conteos[clave] = semaforo == Atrasado ? (atencion, atrasados + 1) : (atencion + 1, atrasados);
        }
        return conteos;
    }

    private sealed class CambiarParametro(ParameterExpression anterior, Expression nuevo) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == anterior ? nuevo : node;
    }
}
