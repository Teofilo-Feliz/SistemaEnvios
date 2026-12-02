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

    /// <summary>
    /// El lote del QR que muestra el chofer. Si venció se devuelve igual, marcado <c>Vencido</c> (y
    /// no se toma). Si no, el primer escaneo lo toma: desde ahí solo esa persona lo abre y lo
    /// confirma; a cualquier otra se le responde Conflict "Ya lo está recibiendo {nombre}.". Un
    /// perfil sin permiso o el propio chofer no lo toman y su intento queda registrado.
    /// </summary>
    Task<Result<LoteSedeResponse>> ObtenerLotePorTokenAsync(Guid token, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El lote del código corto (sin distinguir mayúsculas y sin los espacios de los extremos).
    /// Escribir el código lo toma igual que escanear el QR.
    /// </summary>
    Task<Result<LoteSedeResponse>> ObtenerLotePorCodigoAsync(string codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// Quien no tiene transportes.confirmar escaneó el QR (o escribió el código): si el lote existe,
    /// queda ESCANEO_NO_AUTORIZADO en cada uno de sus envíos; si no, no se registra nada. No lo
    /// toma. Devuelve siempre el Forbidden que se le responde (el mismo mensaje de perfil de siempre).
    /// </summary>
    Task<Result> RegistrarIntentoNoAutorizadoAsync(Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default);

    /// <summary>
    /// El superadministrador suelta el lote tomado al que pertenece el envío (todas sus filas): el
    /// código no cambia y el chofer vuelve a mostrar el mismo QR. Queda ESCANEO_LIBERADO por envío.
    /// Por envío porque la bandeja no expone el token.
    /// </summary>
    Task<Result> LiberarPorEnvioAsync(int envioId, CancellationToken ct = default);

    /// <summary>
    /// Confirma la recepción en la sede, equipo por equipo y todo o nada: con el QR del chofer,
    /// desde la bandeja o, si el chofer no pudo marcar la entrega, en su nombre con motivo. Cada
    /// envío queda en RECIBIDO_TRANSPORTACION, se cierra el tramo del chofer y se avisa a Trámite.
    /// Nadie confirma una entrega suya.
    /// </summary>
    Task<Result<RecibirEnSedeResponse>> RecibirAsync(RecibirEnSedeRequest request, DatosDispositivo dispositivo, CancellationToken ct = default);
}
