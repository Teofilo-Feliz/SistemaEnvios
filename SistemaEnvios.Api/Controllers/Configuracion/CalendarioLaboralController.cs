using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Sección Días laborables de Configuración: días de la semana, interruptor de tiempo laboral y
/// feriados. Leer y cambiar es solo del perfil Global, verificado en el servicio.
/// </summary>
[ApiController]
// Piso de autenticación de la API (todo usuario interno lo tiene). Quién puede leer y escribir lo
// decide el servicio: perfil Global.
[Authorize(Policy = PermissionNames.EnviosConsultar)]
[Route("api/configuracion/calendario")]
public sealed class CalendarioLaboralController(IDiaFeriadoService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken ct) =>
        (await service.ObtenerAsync(ct)).ToActionResult(this);

    [HttpPut("dias")]
    public async Task<IActionResult> CambiarDias([FromBody] CambiarDiasLaborablesRequest request, CancellationToken ct) =>
        (await service.CambiarDiasAsync(request.DiasLaborables, ct)).ToActionResult(this);

    [HttpPut("modo")]
    public async Task<IActionResult> CambiarModo([FromBody] CambiarInterruptorRequest request, CancellationToken ct) =>
        (await service.CambiarModoAsync(request.Activo, ct)).ToActionResult(this);

    [HttpPost("feriados")]
    public async Task<IActionResult> AgregarFeriado([FromBody] GuardarDiaFeriadoRequest request, CancellationToken ct)
    {
        var result = await service.AgregarFeriadoAsync(request, ct);
        return result.IsSuccess ? StatusCode(201, result.Value) : result.ToActionResult(this);
    }

    [HttpPut("feriados/{diaFeriadoId:int}")]
    public async Task<IActionResult> ActualizarFeriado(int diaFeriadoId, [FromBody] GuardarDiaFeriadoRequest request, CancellationToken ct) =>
        (await service.ActualizarFeriadoAsync(diaFeriadoId, request, ct)).ToActionResult(this);

    [HttpDelete("feriados/{diaFeriadoId:int}")]
    public async Task<IActionResult> QuitarFeriado(int diaFeriadoId, CancellationToken ct) =>
        (await service.QuitarFeriadoAsync(diaFeriadoId, ct)).ToActionResult(this);
}
