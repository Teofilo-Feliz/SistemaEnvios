using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Interfaces.Services.Dashboard;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Dashboard;

[ApiController]
[Route("api/dashboard")]
[Authorize(Policy = PermissionNames.EnviosConsultar)]
public sealed class DashboardController(IDashboardService service) : ControllerBase
{
    [HttpGet("resumen")]
    public async Task<IActionResult> Obtener(
        [FromQuery] int meses = 12,
        [FromQuery] string? vista = null,
        [FromQuery] string? modulo = null,
        CancellationToken cancellationToken = default) =>
        (await service.ObtenerAsync(meses, vista, modulo, cancellationToken)).ToActionResult(this);

    [HttpGet("filial")]
    public async Task<IActionResult> Filial(CancellationToken cancellationToken) =>
        (await service.ObtenerFilialAsync(cancellationToken)).ToActionResult(this);

    [HttpGet("transportacion")]
    public async Task<IActionResult> Transportacion(CancellationToken cancellationToken) =>
        (await service.ObtenerTransportacionAsync(cancellationToken)).ToActionResult(this);
}
