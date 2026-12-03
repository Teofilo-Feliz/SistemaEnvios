using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Lo que se consulta de la pantalla del chofer: "Mis envíos" y su historial. Lo usa el chofer y
/// también quien lo supervisa en solo consulta —el superadministrador (Global) y Transportación—, que
/// no tienen el permiso del chofer. El permiso abre la puerta; qué ve cada uno lo decide el servicio
/// (el chofer, lo suyo; quien supervisa, el chofer que elija; los demás, nada).
/// </summary>
[ApiController]
[Route("api/chofer")]
[Authorize(Policy = PoliticasCompuestas.ChoferConsulta)]
public sealed class ChoferConsultaController(IChoferService service) : ControllerBase
{
    /// <param name="choferId">Solo Global: el chofer cuya pantalla ver. Sin él, Global no ve ninguna.</param>
    [HttpGet("envios")]
    public async Task<IActionResult> MisEnvios([FromQuery] int? choferId, CancellationToken ct) =>
        (await service.ListarMisEnviosAsync(choferId, ct)).ToActionResult(this);

    /// <param name="desde">Primer día (aaaa-mm-dd, hora de República Dominicana).</param>
    /// <param name="hasta">Último día, incluido. Hoy si se omite.</param>
    /// <param name="choferId">Solo quien supervisa: el chofer a consultar.</param>
    /// <param name="todos">Solo quien supervisa: el de todos los choferes. Sin esto ni choferId, el propio.</param>
    [HttpGet("historial")]
    public async Task<IActionResult> Historial(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] int? choferId,
        [FromQuery] bool todos, CancellationToken ct) =>
        (await service.ListarHistorialAsync(desde, hasta, choferId, todos, ct)).ToActionResult(this);

    /// <summary>Los choferes para elegir a quién ver. Solo Global (el servicio rechaza a los demás).</summary>
    [HttpGet("historial/choferes")]
    public async Task<IActionResult> Choferes(CancellationToken ct) =>
        (await service.ListarChoferesDelHistorialAsync(ct)).ToActionResult(this);
}
