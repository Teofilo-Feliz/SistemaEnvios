using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="IReglasOperacion"/>
public sealed class ReglasOperacion(SistemaEnviosDbContext db) : IReglasOperacion
{
    private static readonly string[] Codigos =
    [
        ParametrosSistemaCodigos.MinCaracteresMotivo, ParametrosSistemaCodigos.MaxEnviosPorSalida,
        ParametrosSistemaCodigos.MaxEquiposPorAsignacion, ParametrosSistemaCodigos.SonidoNotificacionesActivo,
        ParametrosSistemaCodigos.DiasHistorialPorDefecto, ParametrosSistemaCodigos.PlanDiarioRequerido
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
            Valor(ParametrosSistemaCodigos.PlanDiarioRequerido, ParametrosSistemaPorOmision.PlanDiarioRequerido) == 1);
    }
}
