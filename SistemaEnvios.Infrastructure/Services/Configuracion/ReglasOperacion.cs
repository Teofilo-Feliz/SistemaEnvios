using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="IReglasOperacion"/>
/// <param name="log">Opcional: sin él no se registra la advertencia de los avisos sin configurar.</param>
public sealed class ReglasOperacion(SistemaEnviosDbContext db, ILogger<ReglasOperacion>? log = null) : IReglasOperacion
{
    private static readonly string[] Codigos =
    [
        ParametrosSistemaCodigos.MinCaracteresMotivo, ParametrosSistemaCodigos.MaxEnviosPorSalida,
        ParametrosSistemaCodigos.MaxEquiposPorAsignacion, ParametrosSistemaCodigos.SonidoNotificacionesActivo,
        ParametrosSistemaCodigos.DiasHistorialPorDefecto, ParametrosSistemaCodigos.PlanDiarioRequerido,
        ParametrosSistemaCodigos.SegActualizacionPantallas
    ];

    // Lo leído en esta petición: el mismo valor para todo lo que se valide en ella.
    private int? _minCaracteresMotivo;

    public async Task<int> MinCaracteresMotivoAsync(CancellationToken ct = default) =>
        _minCaracteresMotivo ??= await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.MinCaracteresMotivo,
            ParametrosSistemaPorOmision.MinCaracteresMotivo, ct);

    public async Task<ReglasOperacionResponse> ObtenerAsync(CancellationToken ct = default)
    {
        var valores = await db.ParametrosSistema.AsNoTracking()
            .Where(x => Codigos.Contains(x.Codigo))
            .ToDictionaryAsync(x => x.Codigo, x => x.Valor, ct);
        int Valor(string codigo, int porOmision) => valores.TryGetValue(codigo, out var v) ? v : porOmision;

        return new ReglasOperacionResponse(
            Valor(ParametrosSistemaCodigos.MinCaracteresMotivo, ParametrosSistemaPorOmision.MinCaracteresMotivo),
            Valor(ParametrosSistemaCodigos.MaxEnviosPorSalida, ParametrosSistemaPorOmision.MaxEnviosPorSalida),
            Valor(ParametrosSistemaCodigos.MaxEquiposPorAsignacion, ParametrosSistemaPorOmision.MaxEquiposPorAsignacion),
            Valor(ParametrosSistemaCodigos.SonidoNotificacionesActivo, ParametrosSistemaPorOmision.SonidoNotificacionesActivo) != 0,
            Valor(ParametrosSistemaCodigos.DiasHistorialPorDefecto, ParametrosSistemaPorOmision.DiasHistorialPorDefecto),
            Valor(ParametrosSistemaCodigos.PlanDiarioRequerido, ParametrosSistemaPorOmision.PlanDiarioRequerido) == 1,
            Valor(ParametrosSistemaCodigos.SegActualizacionPantallas, ParametrosSistemaPorOmision.SegActualizacionPantallas))
        {
            TiposQueNoSuenan = await TiposQueNoSuenanAsync(ct)
        };
    }

    /// <summary>
    /// Configuración → Notificaciones: un aviso nuevo de estos tipos no hace sonar la campana. Se
    /// manda la lista de los callados (y no la de los que suenan) para que un tipo sin fila en la
    /// tabla suene, igual que el interceptor lo deja pasar. Sin la tabla (el código publicado antes
    /// que su script) o sin poder leerla, null: suena todo, como antes. Igual que un parámetro que
    /// falta, que vale lo de siempre: estas reglas las piden todas las pantallas y no pueden fallar
    /// por esto.
    /// </summary>
    private async Task<IReadOnlyList<string>?> TiposQueNoSuenanAsync(CancellationToken ct)
    {
        try
        {
            return await db.TiposAviso.AsNoTracking()
                .Where(x => !x.Suena).OrderBy(x => x.Codigo).Select(x => x.Codigo).ToListAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log?.LogWarning(ex, "No se pudo leer TiposAviso: las reglas dicen que suenan todos los avisos (TiposQueNoSuenan = null).");
            return null;
        }
    }
}
