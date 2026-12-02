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
}
