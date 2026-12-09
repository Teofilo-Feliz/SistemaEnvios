using SistemaEnvios.Application.Common;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El calendario laboral vigente (días laborables, feriados e interruptor) para contar las alertas
/// en horas con <see cref="TiempoLaboral"/>.
/// </summary>
/// <remarks>
/// Se recuerda un minuto en la caché compartida: el procesador de alertas y las pantallas lo piden
/// a menudo y cambia muy poco. Quien lo cambie en Configuración llama a <see cref="Invalidar"/>
/// para que valga desde la siguiente lectura.
/// </remarks>
public interface ICalendarioLaboralService
{
    Task<CalendarioLaboral> ObtenerAsync(CancellationToken ct = default);

    /// <summary>Olvida el calendario recordado; la siguiente lectura va a la base.</summary>
    void Invalidar();
}
