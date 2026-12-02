using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Transportación confirma lo que el chofer dice haber dejado en la sede. El permiso
/// (transportes.confirmar) abre la puerta; el servicio exige el perfil (Transportación o Global).
/// Abrir el lote por QR o por código solo pide sesión: así el intento de quien no tiene el permiso
/// llega hasta aquí y queda registrado (QR de un solo uso); se le responde el 403 de siempre.
/// </summary>
[ApiController]
[Route("api/transportacion/recepcion-sede")]
public sealed class RecepcionSedeController(IRecepcionSedeService service, IAuthorizationService autorizacion) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Lotes por confirmar en la sede y, como respaldo, lo que sigue en tránsito hacia ella.</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> Pendientes(CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(ct)).ToActionResult(this);

    /// <summary>
    /// El lote del QR del chofer; si venció se devuelve igual, marcado como vencido. El primer
    /// escaneo de Transportación lo toma. Sin transportes.confirmar: 403 y el intento queda registrado.
    /// </summary>
    [HttpGet("lote/{token:guid}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorToken(Guid token, CancellationToken ct) =>
        await PuedeConfirmarAsync()
            ? (await service.ObtenerLotePorTokenAsync(token, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(token, null, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// El lote del código corto que el chofer muestra (sin distinguir mayúsculas). Escribirlo lo
    /// toma igual que escanear el QR. Sin transportes.confirmar: 403 y el intento queda registrado.
    /// </summary>
    [HttpGet("codigo/{codigo}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorCodigo(string codigo, CancellationToken ct) =>
        await PuedeConfirmarAsync()
            ? (await service.ObtenerLotePorCodigoAsync(codigo, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(null, codigo, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// Confirma la recepción equipo por equipo, todo o nada: con el QR del chofer, desde la bandeja
    /// o en nombre del chofer (con motivo). Reemplaza a POST api/envios/{id}/entrega-en-sede.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> Recibir([FromBody] RecibirEnSedeRequest request, CancellationToken ct) =>
        (await service.RecibirAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// El superadministrador suelta el lote tomado al que pertenece el envío: el código no cambia y
    /// el QR vuelve a servir para cualquiera de Transportación. Por envío porque la bandeja no
    /// expone el token.
    /// </summary>
    [HttpPost("envio/{envioId:int}/liberar")]
    [Authorize(Policy = PermissionNames.ParametrosAdministrar)]
    public async Task<IActionResult> LiberarPorEnvio(int envioId, CancellationToken ct) =>
        (await service.LiberarPorEnvioAsync(envioId, ct)).ToActionResult(this);

    /// <summary>La misma política que antes protegía la ruta, evaluada aquí para registrar a quien no la cumple.</summary>
    private async Task<bool> PuedeConfirmarAsync() =>
        (await autorizacion.AuthorizeAsync(User, PermissionNames.TransportesConfirmar)).Succeeded;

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
