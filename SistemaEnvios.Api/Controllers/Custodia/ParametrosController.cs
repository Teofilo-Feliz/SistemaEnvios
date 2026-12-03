using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Tiempos de alertas y vencimientos de la custodia. Solo el perfil Global (lo verifica el servicio:
/// el perfil sale de los roles del token, no de un permiso).
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede escribir lo decide
// el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
[Route("api/parametros")]
public sealed class ParametrosController(IParametrosSistemaService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct) =>
        (await service.ListarAsync(ct)).ToActionResult(this);

    /// <summary>Sección Códigos QR: cuánto vale cada código, en minutos. Se cambian con el PUT de abajo.</summary>
    [HttpGet("codigos-qr")]
    public async Task<IActionResult> ListarCodigosQr(CancellationToken ct) =>
        (await service.ListarCodigosQrAsync(ct)).ToActionResult(this);

    /// <summary>Sección Límites de operación. Se cambian con el PUT de abajo.</summary>
    [HttpGet("limites")]
    public async Task<IActionResult> ListarLimites(CancellationToken ct) =>
        (await service.ListarLimitesAsync(ct)).ToActionResult(this);

    /// <summary>Sección Notificaciones: el sonido general (0 apagado, 1 encendido). Se cambia con el PUT de abajo.</summary>
    [HttpGet("notificaciones")]
    public async Task<IActionResult> ListarNotificaciones(CancellationToken ct) =>
        (await service.ListarNotificacionesAsync(ct)).ToActionResult(this);

    /// <summary>Sección Plan del día: el interruptor (0 apagado, 1 encendido). Se cambia con el PUT de abajo.</summary>
    [HttpGet("plan-diario")]
    public async Task<IActionResult> ListarPlanDiario(CancellationToken ct) =>
        (await service.ListarPlanDiarioAsync(ct)).ToActionResult(this);

    [HttpPut("{codigo}")]
    public async Task<IActionResult> Actualizar(string codigo, [FromBody] ActualizarParametroRequest request, CancellationToken ct) =>
        (await service.ActualizarAsync(codigo, request, ct)).ToActionResult(this);
}
