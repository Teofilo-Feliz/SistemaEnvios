using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Trámite y Archivo: recoge en Transportación los envíos internos hacia Tecnología y los entrega
/// allí. El permiso abre la puerta (consultar: tramite.traslado o envios.consultar; operar:
/// tramite.traslado); el servicio exige el perfil (Trámite y Archivo o Global) y
/// compara el usuario con el traslado de cada envío.
/// </summary>
[ApiController]
[Route("api/tramite")]
public sealed class TramiteController(ITramiteService service) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Consulta: Trámite y Archivo, o Global para supervisar (el servicio rechaza a los demás).</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PoliticasCompuestas.TramiteConsulta)]
    public async Task<IActionResult> Pendientes(CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(ct)).ToActionResult(this);

    [HttpPost("recoger")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> Recoger([FromBody] RecogerRequest request, CancellationToken ct) =>
        (await service.RecogerAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>"Entregué en Tecnología": solo lo que el usuario lleva encima.</summary>
    [HttpPost("entregar")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> Entregar([FromBody] EntregarTramiteRequest request, CancellationToken ct) =>
        (await service.EntregarAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>Entrega lo que lleva un compañero de Trámite y Archivo, con motivo.</summary>
    [HttpPost("entregar-en-nombre")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> EntregarEnNombre([FromBody] EntregarEnNombreRequest request, CancellationToken ct) =>
        (await service.EntregarEnNombreAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>Vuelve a mostrar el QR y el código de un lote por confirmar; si vencieron, los renueva.</summary>
    [HttpPost("entrega/{token:guid}/renovar")]
    [Authorize(Policy = PoliticasCompuestas.TramiteRenovar)]
    public async Task<IActionResult> RenovarEntrega(Guid token, CancellationToken ct) =>
        (await service.RenovarEntregaAsync(token, ct)).ToActionResult(this);

    /// <summary>Lo mismo por envío: genera el token de los entregados antes de que existiera el QR.</summary>
    [HttpPost("entrega/envio/{envioId:int}/renovar")]
    [Authorize(Policy = PoliticasCompuestas.TramiteRenovar)]
    public async Task<IActionResult> RenovarEntregaPorEnvio(int envioId, CancellationToken ct) =>
        (await service.RenovarEntregaPorEnvioAsync(envioId, ct)).ToActionResult(this);

    /// <param name="desde">Primer día (aaaa-mm-dd, hora de República Dominicana). Seis días antes de <paramref name="hasta"/> si se omite.</param>
    /// <param name="hasta">Último día, incluido. Hoy si se omite.</param>
    [HttpGet("historial")]
    [Authorize(Policy = PoliticasCompuestas.TramiteConsulta)]
    public async Task<IActionResult> Historial([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        (await service.ObtenerHistorialAsync(desde, hasta, ct)).ToActionResult(this);

    /// <summary>
    /// IP y navegador los pone el servidor, igual que en ChoferController. La IP es la que dejan
    /// los ForwardedHeaders ya configurados en Program.cs cuando hay proxy delante.
    /// </summary>
    private DatosDispositivo Dispositivo()
    {
        var agente = Request.Headers.UserAgent.ToString();
        return new DatosDispositivo(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            agente.Length <= LargoDispositivo ? agente : agente[..LargoDispositivo],
            null, null);
    }
}
