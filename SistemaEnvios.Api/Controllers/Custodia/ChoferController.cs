using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Extensions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Controllers.Custodia;

/// <summary>
/// Lo que usa el chofer desde su flota. El permiso dice que es chofer; sobre qué entregas puede
/// actuar lo decide el servicio comparando su usuario con el chofer de cada asignación.
/// </summary>
[ApiController]
[Route("api/chofer")]
[Authorize(Policy = PermissionNames.TransportesChofer)]
public sealed class ChoferController(IChoferService service, ITipoIncidenciaService tiposIncidencia) : ControllerBase
{
    private const int LargoDispositivo = 300;

    /// <summary>
    /// Los tipos activos para "Reportar problema". El chofer solo tiene su permiso, no el de
    /// consultar envíos con el que se lee el catálogo en api/tipos-incidencia.
    /// </summary>
    [HttpGet("tipos-incidencia")]
    public async Task<IActionResult> TiposIncidencia(CancellationToken ct) =>
        (await tiposIncidencia.ListarAsync(new ConsultarTiposIncidenciaRequest(), ct)).ToActionResult(this);

    [HttpGet("envios")]
    public async Task<IActionResult> MisEnvios(CancellationToken ct) =>
        (await service.ListarMisEnviosAsync(ct)).ToActionResult(this);

    /// <param name="desde">"lista" cuando el chofer la abre desde "Mis envíos": no cuenta como escaneo.</param>
    /// <param name="fecha">Día a consultar (aaaa-mm-dd, hora de República Dominicana). Hoy si se omite.</param>
    [HttpGet("historial")]
    public async Task<IActionResult> Historial([FromQuery] DateOnly? fecha, CancellationToken ct) =>
        (await service.ListarHistorialAsync(fecha, ct)).ToActionResult(this);

    [HttpGet("entregas/{token:guid}")]
    public async Task<IActionResult> Abrir(Guid token, [FromQuery] string? desde, CancellationToken ct) =>
        (await service.AbrirEntregaAsync(token, Dispositivo(), escaneado: desde != "lista", ct)).ToActionResult(this);

    /// <summary>El QR de una salida: varios envíos entregados juntos. Cada uno se confirma con su token.</summary>
    [HttpGet("salidas/{token:guid}")]
    public async Task<IActionResult> AbrirSalida(Guid token, [FromQuery] string? desde, CancellationToken ct) =>
        (await service.AbrirSalidaAsync(token, Dispositivo(), escaneado: desde != "lista", ct)).ToActionResult(this);

    [HttpPost("entregas/{token:guid}/confirmacion")]
    public async Task<IActionResult> Confirmar(Guid token, [FromBody] ConfirmarEntregaRequest request, CancellationToken ct) =>
        (await service.ConfirmarEntregaAsync(token, request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// El chofer llegó a la sede y entrega en Transportación lo que trae hacia Tecnología. Queda por
    /// confirmar: la respuesta trae el token del QR y el código corto que Transportación usa.
    /// </summary>
    [HttpPost("entregas-transportacion")]
    public async Task<IActionResult> EntregarEnTransportacion([FromBody] EntregaLoteRequest request, CancellationToken ct) =>
        (await service.EntregarEnTransportacionAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// El QR de la entrega en la sede venció: token y código nuevos para lo que sigue pendiente.
    /// POST porque cambia el lote; si no venció, devuelve los mismos.
    /// </summary>
    /// <param name="liberar">
    /// Solo desde "Generar otro código" con el lote tomado por Transportación: genera uno nuevo
    /// aunque el anterior siga vigente y suelta la toma. Sin él, con toma, responde 409.
    /// </param>
    [HttpPost("entregas-sede/{token:guid}/renovar")]
    public async Task<IActionResult> RenovarEntregaSede(Guid token, [FromQuery] bool liberar = false, CancellationToken ct = default) =>
        (await service.RenovarEntregaSedeAsync(token, liberar, ct)).ToActionResult(this);

    /// <summary>
    /// En qué va el QR de la entrega en la sede (la pantalla lo consulta cada pocos segundos):
    /// Esperando, Escaneado, Confirmado o Vencido. Por envíos: envios=1,2.
    /// </summary>
    /// <param name="token">El del código que muestra la pantalla: si el lote ya tiene otro, codigoReemplazado.</param>
    [HttpGet("entregas-sede/estado")]
    public async Task<IActionResult> EstadoEntregaSede([FromQuery] string? envios, [FromQuery] Guid? token = null, CancellationToken ct = default)
    {
        var ids = Ids(envios);
        if (ids is null)
            return Result<EstadoEntregaQrResponse>.Failure("La lista de envíos no es válida.", ErrorType.Validation).ToActionResult(this);
        return (await service.EstadoEntregaSedeAsync(ids, token, ct)).ToActionResult(this);
    }

    /// <summary>"1,2,3" → [1, 2, 3]; null si alguno no es un número.</summary>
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
    /// El chofer dejó en una filial lo que lleva para ella (todo a la misma filial). Queda por
    /// confirmar: la respuesta trae el token del QR y el código corto que la filial usa. Renovarlo
    /// y su estado van por las mismas rutas que la sede (entregas-sede/…).
    /// </summary>
    [HttpPost("entregas-filial")]
    public async Task<IActionResult> EntregarEnFilial([FromBody] EntregaLoteRequest request, CancellationToken ct) =>
        (await service.EntregarEnFilialAsync(request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>Los equipos de un envío que el chofer lleva, para indicar cuáles faltan o se dañaron.</summary>
    [HttpGet("envios/{envioId:int}/equipos")]
    public async Task<IActionResult> Equipos(int envioId, CancellationToken ct) =>
        (await service.ListarEquiposDeMiEnvioAsync(envioId, ct)).ToActionResult(this);

    /// <summary>El chofer avisa de un problema en el camino; Transportación decide qué hacer.</summary>
    [HttpPost("envios/{envioId:int}/incidencias")]
    public async Task<IActionResult> ReportarIncidencia(int envioId, [FromBody] ReportarIncidenciaRequest request, CancellationToken ct) =>
        (await service.ReportarIncidenciaAsync(envioId, request, Dispositivo(), ct)).ToActionResult(this);

    [HttpPost("entregas/{token:guid}/rechazo")]
    public async Task<IActionResult> Rechazar(Guid token, [FromBody] RechazarEntregaRequest request, CancellationToken ct) =>
        (await service.RechazarEntregaAsync(token, request, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>El chofer reconoce que tiene el envío que quien entregó declaró que se llevó.</summary>
    [HttpPost("envios/{envioId:int}/reconocer-retiro")]
    public async Task<IActionResult> ReconocerRetiro(int envioId, CancellationToken ct) =>
        (await service.ReconocerRetiroDeclaradoAsync(envioId, Dispositivo(), ct)).ToActionResult(this);

    /// <summary>
    /// IP y navegador los pone el servidor, no el teléfono. La IP es la que dejan los
    /// ForwardedHeaders ya configurados en Program.cs cuando hay proxy delante.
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
