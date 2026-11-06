using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Módulo de Configuración. Solo el perfil Global escribe; lo verifica el servicio en cada
/// operación (el perfil sale de los roles del token). El estado de GLPI lo puede leer cualquier
/// usuario autenticado: alimenta el aviso de "validación apagada".
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede escribir lo decide
// el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
[Route("api/configuracion")]
public sealed class ConfiguracionController(IConfiguracionService service) : ControllerBase
{
    [HttpGet("glpi")]
    public async Task<IActionResult> Glpi(CancellationToken ct) =>
        (await service.ObtenerGlpiAsync(ct)).ToActionResult(this);

    [HttpPut("glpi")]
    public async Task<IActionResult> CambiarGlpi([FromBody] CambiarInterruptorRequest request, CancellationToken ct) =>
        (await service.CambiarGlpiAsync(request.Activo, ct)).ToActionResult(this);

    [HttpGet("glpi/tickets-sin-validar")]
    public async Task<IActionResult> TicketsSinValidar([FromQuery] ParametrosPaginaSimple request, CancellationToken ct) =>
        (await service.ListarTicketsSinValidarAsync(request, ct)).ToActionResult(this);

    [HttpPost("glpi/tickets-sin-validar/{envioEquipoId:int}/validar")]
    public async Task<IActionResult> Revalidar(int envioEquipoId, CancellationToken ct) =>
        (await service.RevalidarTicketAsync(envioEquipoId, ct)).ToActionResult(this);

    [HttpPut("glpi/tickets-sin-validar/{envioEquipoId:int}/ticket")]
    public async Task<IActionResult> CorregirTicket(int envioEquipoId, [FromBody] CorregirTicketRequest request, CancellationToken ct) =>
        (await service.CorregirTicketAsync(envioEquipoId, request, ct)).ToActionResult(this);

    [HttpPost("glpi/tickets-sin-validar/validar")]
    public async Task<IActionResult> RevalidarTodos(CancellationToken ct) =>
        (await service.RevalidarTodosAsync(ct)).ToActionResult(this);

    [HttpGet("transporte-privado")]
    public async Task<IActionResult> TransportePrivado(CancellationToken ct) =>
        (await service.ObtenerTransportePrivadoAsync(ct)).ToActionResult(this);

    [HttpPut("transporte-privado")]
    public async Task<IActionResult> CambiarTransportePrivado([FromBody] CambiarInterruptorRequest request, CancellationToken ct) =>
        (await service.CambiarTransportePrivadoAsync(request.Activo, ct)).ToActionResult(this);

    [HttpGet("historial")]
    public async Task<IActionResult> Historial([FromQuery] ConsultarHistorialConfiguracionRequest request, CancellationToken ct) =>
        (await service.ListarHistorialAsync(request, ct)).ToActionResult(this);
}
