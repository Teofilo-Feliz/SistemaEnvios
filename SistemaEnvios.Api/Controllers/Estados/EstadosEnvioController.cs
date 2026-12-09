using Microsoft.AspNetCore.Authorization;
using SistemaEnvios.Application.DTOs.Common;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Estados;

/// <remarks>
/// La política va en cada acción y no en la clase: una política de clase también la exigiría a
/// <see cref="Nombres"/>, que lee cualquier usuario con sesión.
/// </remarks>
[ApiController]
[Route("api/estados-envio")]
public sealed class EstadosEnvioController(
    IEstadoEnvioService estadoService,
    ITransicionEstadoEnvioService transicionService,
    INombresEstadosService nombresService,
    ITiemposEtapaService tiemposService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Listar(
        [FromQuery] ConsultarCatalogoRequest request,
        CancellationToken cancellationToken = default) =>
        (await estadoService.ListarAsync(request, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// El nombre vigente de cada estado, para las etiquetas del frontend. Sin permiso concreto: la
    /// base es la única fuente del nombre y el chofer y Trámite y Archivo no tienen envios.consultar,
    /// así que con la lista de arriba verían los nombres viejos. Son textos de la operación, no datos
    /// de nadie. La FallbackPolicy sigue exigiendo que esté autenticado.
    /// </summary>
    [HttpGet("nombres")]
    [AutenticacionSuficiente]
    public async Task<IActionResult> Nombres(CancellationToken cancellationToken) =>
        Ok(await nombresService.ListarAsync(cancellationToken));

    [HttpGet("{estadoId:int}")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Obtener(int estadoId, CancellationToken cancellationToken) =>
        (await estadoService.ObtenerAsync(estadoId, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// Nombre y descripción del estado (sección Nombres de los estados de Configuración). El piso
    /// de la ruta es el de la API; quién puede cambiarlo lo decide el servicio: perfil Global.
    /// </summary>
    [HttpPut("{estadoId:int}/nombre")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Renombrar(int estadoId, [FromBody] RenombrarEstadoRequest request, CancellationToken cancellationToken) =>
        (await nombresService.RenombrarAsync(estadoId, request, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// Atención y Atrasado de la etapa, en horas (sección Tiempos por etapa de Configuración). Igual
    /// que el nombre: el piso de la ruta es el de la API y el servicio exige el perfil Global.
    /// </summary>
    [HttpPut("{estadoId:int}/tiempos")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> CambiarTiempos(int estadoId, [FromBody] CambiarTiemposEtapaRequest request, CancellationToken cancellationToken) =>
        (await tiemposService.CambiarAsync(estadoId, request, cancellationToken)).ToActionResult(this);

    [HttpGet("transiciones")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> ListarTransiciones(
        [FromQuery] ConsultarCatalogoRequest request,
        CancellationToken cancellationToken = default) =>
        (await transicionService.ListarAsync(request, cancellationToken)).ToActionResult(this);

    [HttpGet("transiciones/{transicionId:int}")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> ObtenerTransicion(int transicionId, CancellationToken cancellationToken) =>
        (await transicionService.ObtenerAsync(transicionId, cancellationToken)).ToActionResult(this);
}
