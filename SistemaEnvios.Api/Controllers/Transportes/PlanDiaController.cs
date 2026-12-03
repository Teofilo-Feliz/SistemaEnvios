using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Transportes;

/// <summary>
/// Plan del día de los choferes (vehículo + ruta). Lo arma Transportación con administrar
/// transportes; los choferes que salen hoy los consulta quien gestiona transportes.
/// </summary>
[ApiController]
[Route("api/plan-dia")]
public sealed class PlanDiaController(IPlanDiaService service) : ControllerBase
{
    /// <summary>El plan de un día (yyyy-MM-dd); sin fecha, hoy en RD.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionNames.TransportesAdministrar)]
    public async Task<IActionResult> Obtener([FromQuery] DateOnly? fecha, CancellationToken ct = default) =>
        (await service.ObtenerAsync(fecha, ct)).ToActionResult(this);

    [HttpPut("{fecha}/choferes/{choferInternoId:int}")]
    [Authorize(Policy = PermissionNames.TransportesAdministrar)]
    public async Task<IActionResult> GuardarFila(DateOnly fecha, int choferInternoId, [FromBody] GuardarPlanChoferRequest request, CancellationToken ct) =>
        (await service.GuardarFilaAsync(fecha, choferInternoId, request, ct)).ToActionResult(this);

    /// <summary>Copia a ese día (yyyy-MM-dd) el plan del día anterior, solo a choferes sin fila.</summary>
    [HttpPost("{fecha}/copiar-ayer")]
    [Authorize(Policy = PermissionNames.TransportesAdministrar)]
    public async Task<IActionResult> CopiarAyer(DateOnly fecha, CancellationToken ct) =>
        (await service.CopiarDelDiaAnteriorAsync(fecha, ct)).ToActionResult(this);

    [HttpPost("hoy/choferes/{id:int}/terminar")]
    [Authorize(Policy = PermissionNames.TransportesAdministrar)]
    public async Task<IActionResult> Terminar(int id, CancellationToken ct) =>
        (await service.TerminarRutaAsync(id, ct)).ToActionResult(this);

    /// <summary>Sin cuerpo o sin vehículo: con el mismo vehículo que llevaba.</summary>
    [HttpPost("hoy/choferes/{id:int}/reabrir")]
    [Authorize(Policy = PermissionNames.TransportesAdministrar)]
    public async Task<IActionResult> Reabrir(int id, [FromBody] ReabrirRutaRequest? request, CancellationToken ct) =>
        (await service.ReabrirAsync(id, request ?? new ReabrirRutaRequest(), ct)).ToActionResult(this);

    /// <summary>Choferes que salen hoy con vehículo y no han terminado su ruta.</summary>
    [HttpGet("hoy/choferes")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> ChoferesHoy(CancellationToken ct = default) =>
        (await service.ChoferesHoyAsync(ct)).ToActionResult(this);

    /// <summary>
    /// Los choferes que la filial puede elegir hoy: con el plan diario requerido, los de su ruta de
    /// hoy; si no, todos los activos. Solo de una ubicación que el usuario alcanza.
    /// </summary>
    [HttpGet("hoy/ruta")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> ChoferesDeRuta([FromQuery] int ubicacionId, CancellationToken ct = default) =>
        (await service.ChoferesDeRutaAsync(ubicacionId, ct)).ToActionResult(this);

    /// <summary>
    /// La filial sin chofer en su ruta de hoy pide un viaje de emergencia (motivo corto). Si ya tiene
    /// una abierta hoy, devuelve esa. Solo para una ubicación que el usuario alcanza.
    /// </summary>
    [HttpPost("solicitudes-emergencia")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> SolicitarEmergencia([FromBody] SolicitarViajeEmergenciaRequest request, CancellationToken ct) =>
        (await service.SolicitarEmergenciaAsync(request, ct)).ToActionResult(this);
}
