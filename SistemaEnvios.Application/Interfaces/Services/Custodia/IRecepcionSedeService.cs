using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Transportación confirma con su propia sesión lo que el chofer dice haber dejado en la sede. Solo
/// los perfiles Transportación y Global.
/// </summary>
public interface IRecepcionSedeService
{
    /// <summary>Los lotes por confirmar en la sede y, como respaldo, lo que sigue en tránsito hacia ella.</summary>
    Task<Result<PendientesSedeResponse>> ObtenerPendientesAsync(CancellationToken ct = default);

    /// <summary>El lote del QR que muestra el chofer. Si venció se devuelve igual, marcado <c>Vencido</c>.</summary>
    Task<Result<LoteSedeResponse>> ObtenerLotePorTokenAsync(Guid token, CancellationToken ct = default);

    /// <summary>El lote del código corto (sin distinguir mayúsculas y sin los espacios de los extremos).</summary>
    Task<Result<LoteSedeResponse>> ObtenerLotePorCodigoAsync(string codigo, CancellationToken ct = default);

    /// <summary>
    /// Confirma la recepción en la sede, equipo por equipo y todo o nada: con el QR del chofer,
    /// desde la bandeja o, si el chofer no pudo marcar la entrega, en su nombre con motivo. Cada
    /// envío queda en RECIBIDO_TRANSPORTACION, se cierra el tramo del chofer y se avisa a Trámite.
    /// Nadie confirma una entrega suya.
    /// </summary>
    Task<Result<RecibirEnSedeResponse>> RecibirAsync(RecibirEnSedeRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
