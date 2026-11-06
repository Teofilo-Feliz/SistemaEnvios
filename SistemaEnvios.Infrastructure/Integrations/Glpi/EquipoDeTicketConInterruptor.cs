using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Integrations.Glpi;

/// <summary>
/// El autocompletado del formulario respeta el interruptor de Configuración: con la validación
/// apagada no se consulta GLPI y el ticket vuelve sin equipo, así que la persona escribe marca,
/// modelo y serie a mano. Sustituye al antiguo interruptor de pruebas Glpi:OmitirValidacion.
/// </summary>
public sealed class EquipoDeTicketConInterruptor(EquipoDeTicketGlpi real, SistemaEnviosDbContext db) : IEquipoDeTicketGlpi
{
    public async Task<Result<EquipoDeTicketResponse>> ObtenerAsync(string numeroTicket, CancellationToken ct = default)
    {
        if (await ValidacionGlpi.EstaActivaAsync(db, ct)) return await real.ObtenerAsync(numeroTicket, ct);
        return int.TryParse(numeroTicket?.Trim(), out var ticket) && ticket > 0
            ? Result<EquipoDeTicketResponse>.Success(new EquipoDeTicketResponse(ticket, null))
            : Result<EquipoDeTicketResponse>.Failure("El número de ticket debe ser un número mayor que cero.", ErrorType.Validation);
    }
}
