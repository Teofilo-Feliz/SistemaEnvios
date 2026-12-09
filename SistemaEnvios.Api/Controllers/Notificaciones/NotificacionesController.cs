using Microsoft.AspNetCore.Authorization;
using SistemaEnvios.Application.DTOs.Notificaciones;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;
namespace SistemaEnvios.Api.Controllers.Notificaciones;
[ApiController][Route("api/notificaciones")]
public sealed class NotificacionesController(INotificacionService service):ControllerBase
{
    [HttpGet][Authorize(Policy=PermissionNames.EnviosConsultar)] public async Task<IActionResult> Listar([FromQuery]
    ConsultarNotificacionesRequest request,CancellationToken ct=default)=>(await service.ListarAsync(request,ct)).ToActionResult(this);

    /// <summary>
    /// La campana: los avisos que le tocan al perfil del usuario. Abierta también a Trámite y
    /// Archivo (solo tramite.traslado); el servicio filtra por perfil.
    /// </summary>
    [HttpGet("mias")][Authorize(Policy=PoliticasCompuestas.NotificacionesPropias)]
    public async Task<IActionResult> Mias([FromQuery] ConsultarMisNotificacionesRequest request, CancellationToken ct = default) =>
        (await service.ListarMiasAsync(request, ct)).ToActionResult(this);

    /// <summary>
    /// Chequeo rápido de la campana: una marca de lo último que llegó al perfil. El navegador la
    /// pide cada pocos segundos y solo carga la campana completa cuando cambia.
    /// </summary>
    [HttpGet("ultima")][Authorize(Policy=PoliticasCompuestas.NotificacionesPropias)]
    public async Task<IActionResult> Ultima(CancellationToken ct = default) =>
        Ok(await service.UltimaMiaAsync(ct));

    /// <summary>
    /// El usuario abrió el aviso: deja de salir en su campana (no en la de los demás). 204, también
    /// si ya estaba leído; 404 si el aviso no es de su campana.
    /// </summary>
    [HttpPost("{id:long}/leida")][Authorize(Policy=PoliticasCompuestas.NotificacionesPropias)]
    public async Task<IActionResult> MarcarLeida(long id, CancellationToken ct = default) =>
        (await service.MarcarLeidaAsync(id, ct)).ToActionResult(this);

    /// <summary>
    /// "Marcar todas como leídas": los pendientes sin leer de su campana, hasta <paramref name="hastaId"/>
    /// (el mayor id que mostraba la lista; vacío: todos). Devuelve cuántos.
    /// </summary>
    [HttpPost("leidas")][Authorize(Policy=PoliticasCompuestas.NotificacionesPropias)]
    public async Task<IActionResult> MarcarTodasLeidas([FromQuery] long? hastaId, CancellationToken ct = default) =>
        (await service.MarcarTodasLeidasAsync(hastaId, ct)).ToActionResult(this);
}
