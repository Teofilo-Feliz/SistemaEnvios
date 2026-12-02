using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// La filial de destino confirma con su propia sesión lo que el chofer dice haberle dejado: leyendo
/// el QR de su teléfono, escribiendo su código corto o, sin ellos, con motivo. Solo el perfil Filial
/// de la filial de destino, o Global.
/// </summary>
public interface IRecepcionFilialService
{
    /// <summary>Los lotes por confirmar en la filial del usuario y lo que sigue en camino hacia ella.</summary>
    Task<Result<PendientesFilialResponse>> ObtenerPendientesAsync(CancellationToken ct = default);

    /// <summary>
    /// El lote del QR del chofer. Vencido se devuelve igual, marcado, sin tomarlo. Si no, el primer
    /// escaneo de alguien de esa filial lo toma; a cualquier otra persona se le responde Conflict
    /// "Ya lo está recibiendo {nombre}.". Otra filial, otro perfil o el propio chofer no lo toman y
    /// su intento queda registrado (ESCANEO_NO_AUTORIZADO).
    /// </summary>
    Task<Result<LoteFilialResponse>> ObtenerLotePorTokenAsync(Guid token, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>El lote del código corto (sin distinguir mayúsculas, espacios ni guiones). Lo toma igual que el QR.</summary>
    Task<Result<LoteFilialResponse>> ObtenerLotePorCodigoAsync(string codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Quien no tiene recepciones.gestionar escaneó el QR o escribió el código: si el lote existe,
    /// queda ESCANEO_NO_AUTORIZADO en cada envío. Devuelve siempre el Forbidden que se le responde.
    /// </summary>
    Task<Result> RegistrarIntentoNoAutorizadoAsync(Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>El superadministrador suelta el lote tomado al que pertenece el envío (como en la sede).</summary>
    Task<Result> LiberarPorEnvioAsync(int envioId, CancellationToken ct = default);

    /// <summary>
    /// Confirma la recepción en la filial, todo o nada: por envío crea la recepción, verifica cada
    /// equipo y la completa (RECIBIDO_FILIAL o con incidencia), cierra el tramo del chofer y deja
    /// RECEPCION_FILIAL con la vía. Cada excepción es una incidencia atribuida al tramo del chofer.
    /// Nadie confirma una entrega suya.
    /// </summary>
    Task<Result<RecibirEnFilialResponse>> RecibirAsync(RecibirEnFilialRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
