using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

/// <summary>
/// Consultas del plan del día que comparten el plan, la creación de envíos, la entrega al chofer y
/// el sello del vehículo. El día siempre es el de RD (<c>DiaRd</c>).
/// </summary>
public static class RutaDelDia
{
    /// <summary>
    /// PLAN_DIARIO_REQUERIDO encendido. Si falta su fila, apagado: el sistema funciona como antes.
    /// </summary>
    public static async Task<bool> RequeridoAsync(SistemaEnviosDbContext db, CancellationToken ct) =>
        await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido,
            ParametrosSistemaPorOmision.PlanDiarioRequerido, ct) != 0;

    /// <summary>Planes de ese día con vehículo y sin terminar.</summary>
    public static IQueryable<PlanDiaChofer> Vigentes(SistemaEnviosDbContext db, DateOnly dia) =>
        db.PlanesDiaChofer.Where(p => p.Fecha == dia && p.VehiculoId != null && !p.TerminoRuta);

    /// <summary>Choferes activos cuyo plan vigente de ese día incluye la filial.</summary>
    public static IQueryable<ChoferInterno> ChoferesDeFilial(SistemaEnviosDbContext db, DateOnly dia, int ubicacionId)
    {
        // En una variable para que EF la incruste como subconsulta.
        var vigentes = Vigentes(db, dia);
        return db.ChoferesInternos.Where(c => c.Activo
            && vigentes.Any(p => p.ChoferInternoId == c.ChoferInternoId && p.Ruta.Any(r => r.UbicacionId == ubicacionId)));
    }
}
