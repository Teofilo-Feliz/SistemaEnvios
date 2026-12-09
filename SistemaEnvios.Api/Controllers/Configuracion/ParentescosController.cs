using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Contracts.Catalogos;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Catálogo de parentescos del transporte privado. Los activos los lee cualquier usuario
/// autenticado (la pantalla del envío los ofrece); la lista completa, crear, renombrar y
/// activar/desactivar es de la sección Parentescos de Configuración, solo del perfil Global,
/// verificado en el servicio.
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede escribir lo decide
// el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
public sealed class ParentescosController(IParentescoService service) : ControllerBase
{
    /// <summary>Para la pantalla del envío. Con activos=false pide la lista completa (solo Global).</summary>
    [HttpGet("api/parentescos")]
    public async Task<IActionResult> ListarParaEnvios([FromQuery] bool activos = true, CancellationToken ct = default) =>
        (activos ? await service.ListarActivosAsync(ct) : await service.ListarAsync(ct)).ToActionResult(this);

    [HttpGet("api/configuracion/parentescos")]
    public async Task<IActionResult> Listar(CancellationToken ct) =>
        (await service.ListarAsync(ct)).ToActionResult(this);

    [HttpPost("api/configuracion/parentescos")]
    public async Task<IActionResult> Crear([FromBody] GuardarParentescoRequest request, CancellationToken ct)
    {
        var result = await service.CrearAsync(request, ct);
        return result.IsSuccess ? StatusCode(201, result.Value) : result.ToActionResult(this);
    }

    [HttpPut("api/configuracion/parentescos/{parentescoId:int}")]
    public async Task<IActionResult> Renombrar(int parentescoId, [FromBody] GuardarParentescoRequest request, CancellationToken ct) =>
        (await service.RenombrarAsync(parentescoId, request, ct)).ToActionResult(this);

    [HttpPut("api/configuracion/parentescos/{parentescoId:int}/activo")]
    public async Task<IActionResult> CambiarActivo(int parentescoId, [FromBody] CambiarActivoRequest request, CancellationToken ct) =>
        (await service.CambiarActivoAsync(parentescoId, request.Activo, ct)).ToActionResult(this);
}
