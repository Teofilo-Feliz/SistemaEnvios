using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Transportación confirma lo que el chofer dice haber dejado en la sede. El permiso
/// (transportes.confirmar) abre la puerta; el servicio exige el perfil (Transportación o Global).
/// </summary>
[ApiController]
[Route("api/transportacion/recepcion-sede")]
public sealed class RecepcionSedeController(IRecepcionSedeService service) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Lotes por confirmar en la sede y, como respaldo, lo que sigue en tránsito hacia ella.</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> Pendientes(CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(ct)).ToActionResult(this);

    /// <summary>El lote del QR del chofer; si venció se devuelve igual, marcado como vencido.</summary>
    [HttpGet("lote/{token:guid}")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> LotePorToken(Guid token, CancellationToken ct) =>
        (await service.ObtenerLotePorTokenAsync(token, ct)).ToActionResult(this);

    /// <summary>El lote del código corto que el chofer muestra (sin distinguir mayúsculas).</summary>
    [HttpGet("codigo/{codigo}")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> LotePorCodigo(string codigo, CancellationToken ct) =>
        (await service.ObtenerLotePorCodigoAsync(codigo, ct)).ToActionResult(this);

    /// <summary>
    /// Confirma la recepción equipo por equipo, todo o nada: con el QR del chofer, desde la bandeja
    /// o en nombre del chofer (con motivo). Reemplaza a POST api/envios/{id}/entrega-en-sede.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> Recibir([FromBody] RecibirEnSedeRequest request, CancellationToken ct) =>
        (await service.RecibirAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>IP y navegador los pone el servidor, igual que en TramiteController y ChoferController.</summary>
    private DatosDispositivo Dispositivo()
    {
        var agente = Request.Headers.UserAgent.ToString();
        return new DatosDispositivo(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            agente.Length <= LargoDispositivo ? agente : agente[..LargoDispositivo],
            null, null);
    }
}
