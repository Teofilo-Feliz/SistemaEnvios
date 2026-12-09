using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Los avisos uno por uno (sección Notificaciones de Configuración): cuáles se crean, a qué áreas
/// van y cuáles suenan. Leer y cambiar es solo del perfil Global, verificado en el servicio. Qué
/// tipos suenan lo leen todos en las reglas de operación (api/configuracion/reglas).
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede leer y escribir lo
// decide el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
[Route("api/configuracion/avisos")]
public sealed class TiposAvisoController(ITiposAvisoService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct) =>
        (await service.ListarAsync(ct)).ToActionResult(this);

    [HttpPut("{codigo}")]
    public async Task<IActionResult> Guardar(string codigo, [FromBody] GuardarTipoAvisoRequest request, CancellationToken ct) =>
        (await service.GuardarAsync(codigo, request, ct)).ToActionResult(this);
}
