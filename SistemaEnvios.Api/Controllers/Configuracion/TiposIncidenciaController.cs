using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Contracts.Catalogos;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Catálogo de tipos de incidencia. Leer lo hace cualquier usuario autenticado (las pantallas que
/// registran incidencias lo piden); crear, renombrar y activar/desactivar solo el perfil Global,
/// verificado en el servicio.
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede escribir lo decide
// el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
[Route("api/tipos-incidencia")]
public sealed class TiposIncidenciaController(ITipoIncidenciaService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] ConsultarTiposIncidenciaRequest request, CancellationToken ct) =>
        (await service.ListarAsync(request, ct)).ToActionResult(this);

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] CrearTipoIncidenciaRequest request, CancellationToken ct)
    {
        var result = await service.CrearAsync(request, ct);
        return result.IsSuccess ? StatusCode(201, result.Value) : result.ToActionResult(this);
    }

    [HttpPut("{codigo}")]
    public async Task<IActionResult> Renombrar(string codigo, [FromBody] ActualizarTipoIncidenciaRequest request, CancellationToken ct) =>
        (await service.RenombrarAsync(codigo, request, ct)).ToActionResult(this);

    [HttpPatch("{codigo}/activo")]
    public async Task<IActionResult> CambiarActivo(string codigo, [FromBody] CambiarActivoRequest request, CancellationToken ct) =>
        (await service.CambiarActivoAsync(codigo, request.Activo, ct)).ToActionResult(this);
}
