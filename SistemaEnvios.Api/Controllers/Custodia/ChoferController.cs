using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Lo que usa el chofer desde su flota. El permiso dice que es chofer; sobre qué entregas puede
/// actuar lo decide el servicio comparando su usuario con el chofer de cada asignación.
/// </summary>
[ApiController]
[Route("api/chofer")]
[Authorize(Policy = PermissionNames.TransportesChofer)]
public sealed class ChoferController(IChoferService service) : ControllerBase
{
    private const int LargoDispositivo = 300;

    [HttpGet("envios")]
    public async Task<IActionResult> MisEnvios(CancellationToken ct) =>
        (await service.ListarMisEnviosAsync(ct)).ToActionResult(this);

    /// <param name="desde">"lista" cuando el chofer la abre desde "Mis envíos": no cuenta como escaneo.</param>
    /// <param name="fecha">Día a consultar (aaaa-mm-dd, hora de República Dominicana). Hoy si se omite.</param>
    [HttpGet("historial")]
    public async Task<IActionResult> Historial([FromQuery] DateOnly? fecha, CancellationToken ct) =>
        (await service.ListarHistorialAsync(fecha, ct)).ToActionResult(this);

    [HttpGet("entregas/{token:guid}")]
    public async Task<IActionResult> Abrir(Guid token, [FromQuery] string? desde, CancellationToken ct) =>
        (await service.AbrirEntregaAsync(token, Dispositivo(), escaneado: desde != "lista", ct)).ToActionResult(this);

    [HttpPost("entregas/{token:guid}/confirmacion")]
    public async Task<IActionResult> Confirmar(Guid token, [FromBody] ConfirmarEntregaRequest request, CancellationToken ct) =>
        (await service.ConfirmarEntregaAsync(token, request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>El chofer llegó a la sede y entrega en Transportación lo que trae hacia Tecnología.</summary>
    [HttpPost("entregas-transportacion")]
    public async Task<IActionResult> EntregarEnTransportacion([FromBody] EntregaLoteRequest request, CancellationToken ct) =>
        (await service.EntregarEnTransportacionAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>El chofer dejó el envío en la filial; la filial todavía tiene que verificarlo.</summary>
    [HttpPost("envios/{envioId:int}/entrega-filial")]
    public async Task<IActionResult> EntregarEnFilial(int envioId, [FromBody] UbicacionChoferRequest? request, CancellationToken ct) =>
        (await service.EntregarEnFilialAsync(envioId, request ?? new UbicacionChoferRequest(), Dispositivo(), ct)).ToActionResult(this);

    [HttpPost("entregas/{token:guid}/rechazo")]
    public async Task<IActionResult> Rechazar(Guid token, [FromBody] RechazarEntregaRequest request, CancellationToken ct) =>
        (await service.RechazarEntregaAsync(token, request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// IP y navegador los pone el servidor, no el teléfono. La IP es la que dejan los
    /// ForwardedHeaders ya configurados en Program.cs cuando hay proxy delante.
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
