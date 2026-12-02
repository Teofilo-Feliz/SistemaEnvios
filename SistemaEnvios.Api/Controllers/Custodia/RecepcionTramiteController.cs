using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Soporte técnico confirma lo que Trámite y Archivo dice haber dejado en Tecnología. El permiso
/// (recepciones.gestionar) abre la puerta; el servicio exige el perfil (Tecnología o Global).
/// Abrir el lote por QR o por código solo pide sesión: así el intento de quien no tiene el permiso
/// llega hasta aquí y queda registrado (QR de un solo uso); se le responde el 403 de siempre.
/// </summary>
[ApiController]
[Route("api/tecnologia/recepcion-tramite")]
public sealed class RecepcionTramiteController(IRecepcionTramiteService service, IAuthorizationService autorizacion) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Lotes por confirmar y lo que Trámite trajo sin marcar la entrega.</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PermissionNames.RecepcionesGestionar)]
    public async Task<IActionResult> Pendientes(CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(ct)).ToActionResult(this);

    /// <summary>
    /// El lote del QR que muestra Trámite; si venció se devuelve igual, marcado como vencido. El
    /// primer escaneo de Tecnología lo toma. Sin recepciones.gestionar: 403 y el intento queda registrado.
    /// </summary>
    [HttpGet("lote/{token:guid}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorToken(Guid token, CancellationToken ct) =>
        await PuedeRecibirAsync()
            ? (await service.ObtenerLotePorTokenAsync(token, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(token, null, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// El lote del código corto que Trámite muestra (sin distinguir mayúsculas). Escribirlo lo toma
    /// igual que escanear el QR. Sin recepciones.gestionar: 403 y el intento queda registrado.
    /// </summary>
    [HttpGet("codigo/{codigo}")]
    [Authorize]
    [AutenticacionSuficiente]
    public async Task<IActionResult> LotePorCodigo(string codigo, CancellationToken ct) =>
        await PuedeRecibirAsync()
            ? (await service.ObtenerLotePorCodigoAsync(codigo, Dispositivo(), ct)).ToActionResult(this)
            : (await service.RegistrarIntentoNoAutorizadoAsync(null, codigo, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// Confirma la recepción equipo por equipo, todo o nada: con el QR de Trámite, con su código
    /// corto o, solo para los envíos de Trámite sin traslado activo, desde la PC sin el código (con motivo).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PermissionNames.RecepcionesGestionar)]
    public async Task<IActionResult> Recibir([FromBody] RecibirDeTramiteRequest request, CancellationToken ct) =>
        (await service.RecibirAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>La misma política que antes protegía la ruta, evaluada aquí para registrar a quien no la cumple.</summary>
    private async Task<bool> PuedeRecibirAsync() =>
        (await autorizacion.AuthorizeAsync(User, PermissionNames.RecepcionesGestionar)).Succeeded;

    /// <summary>IP y navegador los pone el servidor, igual que en RecepcionSedeController.</summary>
    private DatosDispositivo Dispositivo()
    {
        var agente = Request.Headers.UserAgent.ToString();
        return new DatosDispositivo(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            agente.Length <= LargoDispositivo ? agente : agente[..LargoDispositivo],
            null, null);
    }
}
