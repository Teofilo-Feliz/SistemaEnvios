using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Entrega del envío al chofer: la filial en la ida, Transportación en la vuelta. El QR que se
/// muestra lleva el token de la asignación, no el número del envío.
/// </summary>
[ApiController]
[Route("api/envios/{envioId:int}/entrega-chofer")]
public sealed class EntregasChoferController(IEntregaChoferService service) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> Entregar(int envioId, [FromBody] EntregarAChoferRequest? request, CancellationToken ct) =>
        (await service.EntregarAsync(envioId, request ?? new EntregarAChoferRequest(), ct)).ToActionResult(this);

    /// <summary>Estado en vivo de la entrega, para la pantalla que muestra el QR.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Estado(int envioId, CancellationToken ct) =>
        (await service.ObtenerEstadoAsync(envioId, ct)).ToActionResult(this);

    /// <summary>
    /// Algo pasó en el camino: Transportación le pasa el envío a otro chofer, que confirma los
    /// equipos desde su lista. Además del permiso, el servicio exige perfil de Transportación.
    /// </summary>
    [HttpPost("~/api/envios/{envioId:int}/cambio-chofer")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> CambiarChofer(int envioId, [FromBody] CambiarChoferEnRutaRequest request, CancellationToken ct) =>
        (await service.CambiarChoferEnRutaAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>La incidencia en el camino se resolvió: sigue el mismo chofer.</summary>
    [HttpPost("~/api/envios/{envioId:int}/continuar-en-ruta")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> ContinuarEnRuta(int envioId, [FromBody] ContinuarEnRutaRequest request, CancellationToken ct) =>
        (await service.ContinuarEnRutaAsync(envioId, request, ct)).ToActionResult(this);
}
