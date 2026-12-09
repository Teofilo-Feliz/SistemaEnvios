using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Calendario laboral fijo para las pruebas que no tratan de él: por omisión, tiempo de reloj
/// (interruptor apagado), así las horas en la etapa son las del reloj.
/// </summary>
internal sealed class CalendarioDePrueba(CalendarioLaboral calendario) : ICalendarioLaboralService
{
    public static readonly CalendarioLaboral DeReloj = new(false, 63, new HashSet<DateOnly>());

    public Task<CalendarioLaboral> ObtenerAsync(CancellationToken ct = default) => Task.FromResult(calendario);

    public void Invalidar() { }
}
