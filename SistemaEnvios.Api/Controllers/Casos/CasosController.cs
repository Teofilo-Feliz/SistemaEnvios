using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Casos;

/// <summary>
/// Casos abiertos de los equipos. Quitar un equipo de su filial o descartarlo (lo que cierra un
/// caso que no termina con el equipo de vuelta) vive en el módulo de Equipos.
/// </summary>
[ApiController]
[Route("api/casos")]
public sealed class CasosController(ICasoEquipoService service) : ControllerBase
{
    /// <summary>El caso abierto de un equipo: de aquí sale el ticket que hereda el envío.</summary>
    [HttpGet("equipo/{equipoId:int}")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> DeEquipo(int equipoId, CancellationToken cancellationToken) =>
        (await service.ConsultarDeEquipoAsync(equipoId, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// Lo que Tecnología puede mandar a una filial. Pide envios.crear y no envios.consultar
    /// porque solo sirve para armar un envío: quien no puede crearlo no tiene por qué ver el
    /// inventario completo de la sede con los tickets de todas las filiales.
    /// </summary>
    [HttpGet("equipos-en-tecnologia")]
    [Authorize(Policy = PermissionNames.EnviosCrear)]
    public async Task<IActionResult> EquiposEnTecnologia(
        [FromQuery] ConsultarEquiposEnTecnologiaRequest request, CancellationToken cancellationToken) =>
        (await service.ListarEquiposEnTecnologiaAsync(request, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// Los equipos de la filial del usuario que salieron y no han vuelto, con el estado en que
    /// van. Solo para el perfil Filial; el servicio decide la filial, no el navegador.
    /// </summary>
    [HttpGet("fuera-de-mi-filial")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> FueraDeMiFilial(
        [FromQuery] ConsultarEquiposFueraRequest request, CancellationToken cancellationToken) =>
        (await service.ListarFueraDeMiFilialAsync(request, cancellationToken)).ToActionResult(this);
}
