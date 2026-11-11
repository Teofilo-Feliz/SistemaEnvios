using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Entrega del envío al chofer: la filial en la ida, Transportación en la vuelta. El QR que se
/// muestra lleva el token de la asignación, no el número del envío.
/// </summary>
[ApiController]
[Route("api/envios/{envioId:int}/entrega-chofer")]
public sealed class EntregasChoferController(IEntregaChoferService service) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> Entregar(int envioId, [FromBody] EntregarAChoferRequest? request, CancellationToken ct) =>
        (await service.EntregarAsync(envioId, request ?? new EntregarAChoferRequest(), ct)).ToActionResult(this);

    /// <summary>Estado en vivo de la entrega, para la pantalla que muestra el QR.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Estado(int envioId, CancellationToken ct) =>
        (await service.ObtenerEstadoAsync(envioId, ct)).ToActionResult(this);

    /// <summary>
    /// Algo pasó en el camino: Transportación le pasa el envío a otro chofer, que confirma los
    /// equipos desde su lista. Además del permiso, el servicio exige perfil de Transportación.
    /// </summary>
    [HttpPost("~/api/envios/{envioId:int}/cambio-chofer")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> CambiarChofer(int envioId, [FromBody] CambiarChoferEnRutaRequest request, CancellationToken ct) =>
        (await service.CambiarChoferEnRutaAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Varios envíos pasan juntos a otro chofer. Todo o nada.</summary>
    [HttpPost("~/api/envios/cambio-chofer")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> CambiarChoferEnLote([FromBody] CambiarChoferEnLoteRequest request, CancellationToken ct) =>
        (await service.CambiarChoferEnLoteAsync(request, ct)).ToActionResult(this);

    /// <summary>
    /// Varios envíos (hasta 15) salen con el mismo chofer y un solo QR: registra el transporte
    /// institucional y la entrega de cada uno. Todo o nada.
    /// </summary>
    [HttpPost("~/api/envios/salida-chofer")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> EntregarEnSalida([FromBody] EntregarSalidaRequest request, CancellationToken ct) =>
        (await service.EntregarEnSalidaAsync(request, ct)).ToActionResult(this);

    /// <summary>Estado en vivo de cada envío de la salida, para la pantalla que muestra su QR.</summary>
    [HttpGet("~/api/envios/salida-chofer/{token:guid}")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> EstadoSalida(Guid token, CancellationToken ct) =>
        (await service.ObtenerSalidaAsync(token, ct)).ToActionResult(this);

    /// <summary>Transportación registra un problema en el camino sin cambiar de chofer.</summary>
    [HttpPost("~/api/envios/{envioId:int}/incidencia-en-ruta")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> ReportarIncidencia(int envioId, [FromBody] ReportarIncidenciaRequest request, CancellationToken ct) =>
        (await service.ReportarIncidenciaEnRutaAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Envíos en camino con un chofer interno (vista "Envíos en ruta").</summary>
    [HttpGet("~/api/custodia/en-ruta")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> EnRuta(CancellationToken ct) =>
        (await service.ListarEnRutaAsync(ct)).ToActionResult(this);

    /// <summary>La incidencia en el camino se resolvió: sigue el mismo chofer.</summary>
    [HttpPost("~/api/envios/{envioId:int}/continuar-en-ruta")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> ContinuarEnRuta(int envioId, [FromBody] ContinuarEnRutaRequest request, CancellationToken ct) =>
        (await service.ContinuarEnRutaAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Quien entregó declara que el chofer se llevó el envío sin confirmar (solo si escaneó).</summary>
    [HttpPost("~/api/envios/{envioId:int}/retiro-declarado")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> DeclararRetiro(int envioId, [FromBody] MotivoRequest request, CancellationToken ct) =>
        (await service.DeclararRetiroAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Transportación confirma en nombre del chofer. Además del permiso, el servicio exige su perfil.</summary>
    /// <summary>Transportación recibió en la sede lo que trae un chofer que no puede marcarlo él mismo.</summary>
    [HttpPost("~/api/envios/{envioId:int}/entrega-en-sede")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> EntregaEnSede(int envioId, [FromBody] MotivoRequest request, CancellationToken ct) =>
        (await service.RegistrarEntregaEnSedeAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Anula una entrega al chofer que quedó sin confirmar; en un cambio en ruta, vuelve al anterior.</summary>
    [HttpPost("~/api/envios/{envioId:int}/anular-entrega")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> AnularEntrega(int envioId, [FromBody] MotivoRequest request, CancellationToken ct) =>
        (await service.AnularEntregaPendienteAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Deshace un "entregué en la filial" marcado por error: vuelve a estar en camino con el chofer.</summary>
    [HttpPost("~/api/envios/{envioId:int}/deshacer-entrega-filial")]
    [Authorize(Policy = PermissionNames.TransportesGestionar)]
    public async Task<IActionResult> DeshacerEntregaFilial(int envioId, [FromBody] MotivoRequest request, CancellationToken ct) =>
        (await service.DeshacerEntregaEnFilialAsync(envioId, request, ct)).ToActionResult(this);

    [HttpPost("~/api/envios/{envioId:int}/confirmacion-manual")]
    [Authorize(Policy = PermissionNames.TransportesConfirmar)]
    public async Task<IActionResult> ConfirmarManual(int envioId, [FromBody] MotivoRequest request, CancellationToken ct) =>
        (await service.ConfirmarManualAsync(envioId, request, ct)).ToActionResult(this);

    /// <summary>Alertas de custodia sin resolver, en el alcance del usuario.</summary>
    [HttpGet("~/api/custodia/alertas")]
    [Authorize(Policy = PermissionNames.EnviosConsultar)]
    public async Task<IActionResult> Alertas(CancellationToken ct) =>
        (await service.ListarAlertasAbiertasAsync(ct)).ToActionResult(this);
}
