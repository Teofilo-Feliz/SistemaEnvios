using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>Plan del día de los choferes (vehículo + ruta de filiales), por día de RD.</summary>
public interface IPlanDiaService
{
    /// <summary>El plan de ese día; sin fecha, hoy en RD.</summary>
    Task<Result<PlanDiaResponse>> ObtenerAsync(DateOnly? fecha, CancellationToken ct = default);

    /// <summary>Crea o actualiza la única fila del chofer ese día (hoy o futuro).</summary>
    Task<Result<FilaPlanDiaResponse>> GuardarFilaAsync(DateOnly fecha, int choferInternoId, GuardarPlanChoferRequest request, CancellationToken ct = default);

    /// <summary>
    /// Copia vehículo y ruta del día anterior a los choferes que aún no tienen fila ese día (hoy o
    /// futuro), sin pisar nada; omite y cuenta lo que ya no vale.
    /// </summary>
    Task<Result<CopiaPlanResponse>> CopiarDelDiaAnteriorAsync(DateOnly fecha, CancellationToken ct = default);

    /// <summary>"Terminó su ruta" hoy (RD): libera el vehículo. Solo sin envíos a su cargo.</summary>
    Task<Result<FilaPlanDiaResponse>> TerminarRutaAsync(int choferInternoId, CancellationToken ct = default);

    /// <summary>Reabre la fila de hoy (RD) de un chofer que terminó, con el mismo vehículo u otro libre.</summary>
    Task<Result<FilaPlanDiaResponse>> ReabrirAsync(int choferInternoId, ReabrirRutaRequest request, CancellationToken ct = default);

    /// <summary>Choferes con vehículo hoy y sin terminar: el aviso de Transportación.</summary>
    Task<Result<IReadOnlyList<ChoferPlanHoyResponse>>> ChoferesHoyAsync(CancellationToken ct = default);

    /// <summary>
    /// Requerido=true: los choferes de la ruta de hoy de esa filial (activos, plan con vehículo, sin terminar).
    /// Requerido=false: todos los choferes activos. Verifica alcance.VerificarUbicacionAsync(ubicacionId).
    /// </summary>
    Task<Result<ChoferesDeRutaResponse>> ChoferesDeRutaAsync(int ubicacionId, CancellationToken ct = default);

    /// <summary>
    /// La filial sin chofer en su ruta de hoy (RD) pide un viaje de emergencia: crea la solicitud y
    /// el aviso a Transportación. Si ya tiene una abierta hoy, devuelve esa (YaExistia) sin aviso
    /// nuevo. Verifica alcance.VerificarUbicacionAsync(ubicacionId).
    /// </summary>
    Task<Result<SolicitudViajeEmergenciaResponse>> SolicitarEmergenciaAsync(SolicitarViajeEmergenciaRequest request, CancellationToken ct = default);
}
