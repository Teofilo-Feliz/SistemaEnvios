using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// Sección Días laborables de Configuración: los días de la semana que cuentan, el interruptor
/// "Las alertas cuentan solo días laborables" y los feriados. Leer y cambiar es solo del perfil
/// Global; todo cambio queda en el historial de Configuración y olvida el calendario recordado
/// (<see cref="ICalendarioLaboralService.Invalidar"/>).
/// </summary>
public interface IDiaFeriadoService
{
    Task<Result<CalendarioLaboralResponse>> ObtenerAsync(CancellationToken ct = default);

    Task<Result> CambiarDiasAsync(int diasLaborables, CancellationToken ct = default);

    Task<Result> CambiarModoAsync(bool activo, CancellationToken ct = default);

    /// <returns>El id del feriado creado.</returns>
    Task<Result<int>> AgregarFeriadoAsync(GuardarDiaFeriadoRequest request, CancellationToken ct = default);

    Task<Result> ActualizarFeriadoAsync(int diaFeriadoId, GuardarDiaFeriadoRequest request, CancellationToken ct = default);

    Task<Result> QuitarFeriadoAsync(int diaFeriadoId, CancellationToken ct = default);
}
