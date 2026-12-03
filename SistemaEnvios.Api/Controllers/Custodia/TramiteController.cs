using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Trámite y Archivo: recoge en Transportación los envíos internos hacia Tecnología y los entrega
/// allí. El permiso abre la puerta (consultar: tramite.traslado o envios.consultar; operar:
/// tramite.traslado); el servicio exige el perfil (Trámite y Archivo o Global) y
/// compara el usuario con el traslado de cada envío.
/// </summary>
[ApiController]
[Route("api/tramite")]
public sealed class TramiteController(ITramiteService service) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>Consulta: Trámite y Archivo, o Global para supervisar (el servicio rechaza a los demás).</summary>
    [HttpGet("pendientes")]
    [Authorize(Policy = PoliticasCompuestas.TramiteConsulta)]
    public async Task<IActionResult> Pendientes([FromQuery] Guid? usuarioId, CancellationToken ct) =>
        (await service.ObtenerPendientesAsync(usuarioId, ct)).ToActionResult(this);

    [HttpPost("recoger")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> Recoger([FromBody] RecogerRequest request, CancellationToken ct) =>
        (await service.RecogerAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>"Entregué en Tecnología": solo lo que el usuario lleva encima.</summary>
    [HttpPost("entregar")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> Entregar([FromBody] EntregarTramiteRequest request, CancellationToken ct) =>
        (await service.EntregarAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>Entrega lo que lleva un compañero de Trámite y Archivo, con motivo.</summary>
    [HttpPost("entregar-en-nombre")]
    [Authorize(Policy = PermissionNames.TramiteTraslado)]
    public async Task<IActionResult> EntregarEnNombre([FromBody] EntregarEnNombreRequest request, CancellationToken ct) =>
        (await service.EntregarEnNombreAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>Vuelve a mostrar el QR y el código de un lote por confirmar; si vencieron, los renueva.</summary>
    /// <param name="liberar">
    /// Solo desde "Generar otro código" con el lote tomado por Tecnología: genera uno nuevo aunque
    /// el anterior siga vigente y suelta la toma. Sin él, con toma, responde 409.
    /// </param>
    [HttpPost("entrega/{token:guid}/renovar")]
    [Authorize(Policy = PoliticasCompuestas.TramiteRenovar)]
    public async Task<IActionResult> RenovarEntrega(Guid token, [FromQuery] bool liberar = false, CancellationToken ct = default) =>
        (await service.RenovarEntregaAsync(token, liberar, ct)).ToActionResult(this);

    /// <summary>
    /// En qué va el QR que Trámite muestra en Tecnología (la pantalla lo consulta cada pocos
    /// segundos): Esperando, Escaneado, Confirmado o Vencido. Por envíos: envios=1,2. Los mismos
    /// que pueden renovar el código.
    /// </summary>
    /// <param name="token">El del código que muestra la pantalla: si el lote ya tiene otro, codigoReemplazado.</param>
    [HttpGet("entrega/estado")]
    [Authorize(Policy = PoliticasCompuestas.TramiteRenovar)]
    public async Task<IActionResult> EstadoEntrega([FromQuery] string? envios, [FromQuery] Guid? token = null, CancellationToken ct = default)
    {
        var ids = Ids(envios);
        if (ids is null)
            return Result<EstadoEntregaQrResponse>.Failure("La lista de envíos no es válida.", ErrorType.Validation).ToActionResult(this);
        return (await service.EstadoEntregaAsync(ids, token, ct)).ToActionResult(this);
    }

    /// <summary>"1,2,3" → [1, 2, 3]; null si alguno no es un número (como en ChoferController).</summary>
    private static List<int>? Ids(string? lista)
    {
        var ids = new List<int>();
        foreach (var parte in (lista ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(parte, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id))
                return null;
            ids.Add(id);
        }
        return ids;
    }

    /// <summary>
    /// Lo mismo por envío: genera el token de los entregados antes de que existiera el QR, y es la
    /// vía del superadministrador para los lotes ajenos, que ve sin token.
    /// </summary>
    /// <param name="liberar">Como por token: con el lote tomado, genera otro y suelta la toma.</param>
    [HttpPost("entrega/envio/{envioId:int}/renovar")]
    [Authorize(Policy = PoliticasCompuestas.TramiteRenovar)]
    public async Task<IActionResult> RenovarEntregaPorEnvio(int envioId, [FromQuery] bool liberar = false, CancellationToken ct = default) =>
        (await service.RenovarEntregaPorEnvioAsync(envioId, liberar, ct)).ToActionResult(this);

    /// <param name="desde">Primer día (aaaa-mm-dd, hora de República Dominicana). Seis días antes de <paramref name="hasta"/> si se omite.</param>
    /// <param name="hasta">Último día, incluido. Hoy si se omite.</param>
    /// <param name="usuarioId">Solo Global: el usuario a consultar. Sin él, Global ve el de todos.</param>
    [HttpGet("historial")]
    [Authorize(Policy = PoliticasCompuestas.TramiteConsulta)]
    public async Task<IActionResult> Historial([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] Guid? usuarioId, CancellationToken ct) =>
        (await service.ObtenerHistorialAsync(desde, hasta, usuarioId, ct)).ToActionResult(this);

    /// <summary>Los usuarios para el filtro del historial. Solo Global (el servicio rechaza a los demás).</summary>
    [HttpGet("historial/usuarios")]
    [Authorize(Policy = PoliticasCompuestas.TramiteConsulta)]
    public async Task<IActionResult> UsuariosDelHistorial(CancellationToken ct) =>
        (await service.ListarUsuariosDelHistorialAsync(ct)).ToActionResult(this);

    /// <summary>
    /// IP y navegador los pone el servidor, igual que en ChoferController. La IP es la que dejan
    /// los ForwardedHeaders ya configurados en Program.cs cuando hay proxy delante.
    /// </summary>
    private DatosDispositivo Dispositivo()
    {
        var agente = Request.Headers.UserAgent.ToString();
        return new DatosDispositivo(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            agente.Length <= LargoDispositivo ? agente : agente[..LargoDispositivo],
            null, null);
    }
}
