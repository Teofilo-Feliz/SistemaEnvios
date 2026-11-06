using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Monitor de custodia y línea de tiempo del envío. Solo lectura; el alcance lo decide el
/// servicio (el chofer no entra aunque tuviera el permiso).
/// </summary>
[ApiController]
public sealed class MonitorCustodiaController(IMonitorCustodiaService service) : ControllerBase
{
    [HttpGet("api/custodia/eventos")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Eventos([FromQuery] ConsultarEventosCustodiaRequest request, CancellationToken ct) =>
        (await service.ConsultarEventosAsync(request, ct)).ToActionResult(this);

    [HttpGet("api/custodia/indicadores")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Indicadores(CancellationToken ct) =>
        (await service.ObtenerIndicadoresAsync(ct)).ToActionResult(this);

    [HttpGet("api/custodia/eventos/exportar")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Exportar([FromQuery] ConsultarEventosCustodiaRequest request, CancellationToken ct)
    {
        var r = await service.ExportarAsync(request, ct);
        return r.IsSuccess ? File(r.Value!.Contenido, "text/csv; charset=utf-8", r.Value.Nombre) : r.ToActionResult(this);
    }

    [HttpGet("api/envios/{envioId:int}/linea-de-tiempo")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> LineaDeTiempo(int envioId, CancellationToken ct) =>
        (await service.ObtenerLineaDeTiempoAsync(envioId, ct)).ToActionResult(this);
}
