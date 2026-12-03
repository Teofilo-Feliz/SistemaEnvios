using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Contracts.Catalogos;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Catalogos;

/// <summary>
/// Vehículos de la institución. Los mantiene Transportación (pantalla Transporte) y los usa en el
/// plan del día; todo, incluso leer, pide administrar transportes.
/// </summary>
[ApiController]
[Route("api/vehiculos")]
[Authorize(Policy = PermissionNames.TransportesAdministrar)]
public sealed class VehiculosController(IVehiculoService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] ConsultarVehiculosRequest request, CancellationToken ct = default) =>
        (await service.ListarAsync(request, ct)).ToActionResult(this);

    [HttpGet("activos")]
    public async Task<IActionResult> Activos(CancellationToken ct = default) =>
        (await service.ListarActivosAsync(ct)).ToActionResult(this);

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] GuardarVehiculoRequest r, CancellationToken ct)
    {
        var x = await service.CrearAsync(r, ct);
        return x.IsSuccess ? StatusCode(201, x.Value) : x.ToActionResult(this);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Actualizar(int id, [FromBody] GuardarVehiculoRequest r, CancellationToken ct) =>
        (await service.ActualizarAsync(new()
        {
            VehiculoId = id, Placa = r.Placa, Marca = r.Marca, Modelo = r.Modelo, Color = r.Color, Tipo = r.Tipo
        }, ct)).ToActionResult(this);

    [HttpPatch("{id:int}/activo")]
    public async Task<IActionResult> CambiarActivo(int id, [FromBody] CambiarActivoRequest r, CancellationToken ct) =>
        (await service.CambiarActivoAsync(id, r.Activo, ct)).ToActionResult(this);
}
