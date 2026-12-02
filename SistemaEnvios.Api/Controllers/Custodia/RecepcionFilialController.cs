using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// La filial de destino confirma lo que el chofer dice haberle dejado. El permiso
/// (recepciones.gestionar) abre la puerta; el servicio exige el perfil (Filial de esa filial, o
/// Global). Abrir el lote por QR o por código solo pide sesión: así el intento de quien no tiene el
/// permiso llega hasta aquí y queda registrado (QR de un solo uso); se le responde el 403 de siempre.
/// </summary>
[ApiController]
[Route("api/filial/recepcion-chofer")]
public sealed class RecepcionFilialController(IRecepcionFilialService service, IAuthorizationService autorizacion) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Lotes por confirmar en la filial y lo que sigue en camino hacia ella (para recibir sin código, con motivo).</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PermissionNames.RecepcionesGestionar)]
    public async Task<IActionResult> Pendientes(CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(ct)).ToActionResult(this);

    /// <summary>
    /// El lote del QR del chofer; vencido se devuelve igual, marcado. El primer escaneo de la filial
    /// lo toma. Sin recepciones.gestionar: 403 y el intento queda registrado.
    /// </summary>
    [HttpGet("lote/{token:guid}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorToken(Guid token, CancellationToken ct) =>
        await PuedeRecibirAsync()
            ? (await service.ObtenerLotePorTokenAsync(token, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(token, null, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>El lote del código corto que muestra el chofer. Escribirlo lo toma igual que escanear el QR.</summary>
    [HttpGet("codigo/{codigo}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorCodigo(string codigo, CancellationToken ct) =>
        await PuedeRecibirAsync()
            ? (await service.ObtenerLotePorCodigoAsync(codigo, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(null, codigo, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// Confirma la recepción equipo por equipo, todo o nada: con el QR o el código del chofer, o sin
    /// ellos con motivo.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PermissionNames.RecepcionesGestionar)]
    public async Task<IActionResult> Recibir([FromBody] RecibirEnFilialRequest request, CancellationToken ct) =>
        (await service.RecibirAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>El superadministrador suelta el lote tomado al que pertenece el envío.</summary>
    [HttpPost("envio/{envioId:int}/liberar")]
    [Authorize(Policy = PermissionNames.ParametrosAdministrar)]
    public async Task<IActionResult> LiberarPorEnvio(int envioId, CancellationToken ct) =>
        (await service.LiberarPorEnvioAsync(envioId, ct)).ToActionResult(this);

    private async Task<bool> PuedeRecibirAsync() =>
        (await autorizacion.AuthorizeAsync(User, PermissionNames.RecepcionesGestionar)).Succeeded;

    /// <summary>IP y navegador los pone el servidor, igual que en los demás controladores de custodia.</summary>
    private DatosDispositivo Dispositivo()
    {
        var agente = Request.Headers.UserAgent.ToString();
        return new DatosDispositivo(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            agente.Length <= LargoDispositivo ? agente : agente[..LargoDispositivo],
            null, null);
    }
}
