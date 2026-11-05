using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;

namespace SistemaEnvios.Api.Infrastructure;

/// <summary>
/// PROVISIONAL, solo para QA y desarrollo: reemplaza la consulta a GLPI cuando
/// <c>Glpi:OmitirValidacion</c> es true. Todo ticket pasa y ninguno trae equipo, así que el
/// formulario pide marca, modelo y serie a mano.
/// </summary>
/// <remarks>
/// Existe porque con GLPI caído la validación real espera los reintentos (hasta unos 45 s) antes
/// de dejar pasar, y el navegador abandona a los 20 s: no se podía crear un envío para probar.
/// Program.cs no lo registra en Producción. Se quita al volver GLPI.
/// </remarks>
public sealed class GlpiOmitidoParaPruebas(ILogger<GlpiOmitidoParaPruebas> registro)
    : IValidadorTicketGlpi, IEquipoDeTicketGlpi
{
    public Task<Result> ValidarAsync(string numeroTicket, CancellationToken ct = default) => Pasa(numeroTicket);

    public Task<Result> ValidarVariosAsync(IReadOnlyCollection<string> numerosTicket, CancellationToken ct = default) =>
        Pasa(string.Join(", ", numerosTicket));

    public Task<Result> ValidarParaEquipoAsync(string numeroTicket, string? numeroSerie, CancellationToken ct = default) =>
        Pasa(numeroTicket);

    public Task<Result<EquipoDeTicketResponse>> ObtenerAsync(string numeroTicket, CancellationToken ct = default) =>
        Task.FromResult(int.TryParse(numeroTicket?.Trim(), out var ticket) && ticket > 0
            ? Result<EquipoDeTicketResponse>.Success(new EquipoDeTicketResponse(ticket, null))
            : Result<EquipoDeTicketResponse>.Failure("El número de ticket debe ser un número mayor que cero.", ErrorType.Validation));

    private Task<Result> Pasa(string tickets)
    {
        registro.LogWarning("Validación con GLPI omitida (Glpi:OmitirValidacion) para el ticket {Tickets}.", tickets);
        return Task.FromResult(Result.Success());
    }
}
