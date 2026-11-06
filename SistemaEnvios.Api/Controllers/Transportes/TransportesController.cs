using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Transportes;

[ApiController]
[Route("api/transportes")]
public sealed class TransportesController(ITransporteService service) : ControllerBase
{
    [HttpGet("por-envio/{envioId:int}")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> ObtenerPorEnvio(int envioId, CancellationToken cancellationToken) =>
        (await service.ObtenerPorEnvioAsync(envioId, cancellationToken)).ToActionResult(this);

    /// <summary>"Recepción del chofer": entregado al chofer, que todavía no confirma con el QR.</summary>
    [HttpGet("pendientes-custodia")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> PendientesDeCustodia([FromQuery] ParametrosPaginaSimple request, CancellationToken cancellationToken) =>
        (await service.ListarPendientesDeCustodiaAsync(request, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> Crear(
        [FromBody] CrearTransporteRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.CrearAsync(request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(ObtenerPorEnvio), new { envioId = request.EnvioId }, result.Value)
            : result.ToActionResult(this);
    }

    [HttpPut("{transporteId:int}")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> Actualizar(
        int transporteId,
        [FromBody] ActualizarTransporteRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ActualizarTransporteRequest
        {
            TransporteId = transporteId,
            TipoTransporteId = request.TipoTransporteId,
            ChoferInternoId = request.ChoferInternoId,
            NombreResponsable = request.NombreResponsable,
            Parentesco = request.Parentesco,
            TipoDocumento = request.TipoDocumento,
            DocumentoResponsable = request.DocumentoResponsable,
            PlacaVehiculo = request.PlacaVehiculo,
            Observaciones = request.Observaciones
        };
        return (await service.ActualizarAsync(command, cancellationToken)).ToActionResult(this);
    }
}
