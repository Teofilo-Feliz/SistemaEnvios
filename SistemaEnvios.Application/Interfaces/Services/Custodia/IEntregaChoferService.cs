using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Lo que hace quien entrega el envío al chofer: la filial en la ida, Transportación en la vuelta.
/// </summary>
public interface IEntregaChoferService
{
    /// <summary>
    /// Pasa el envío a ENTREGADO_CHOFER y crea la asignación pendiente con su token de QR. La
    /// responsabilidad sigue siendo de quien entrega hasta que el chofer confirme.
    /// </summary>
    Task<Result<EntregaChoferEstadoResponse>> EntregarAsync(int envioId, EntregarAChoferRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación entrega varios envíos (1 a 15) al mismo chofer con un solo QR: registra el
    /// transporte institucional de cada uno y lo entrega al chofer. Todo o nada. Después cada
    /// envío se confirma o rechaza por separado.
    /// </summary>
    Task<Result<SalidaChoferResponse>> EntregarEnSalidaAsync(EntregarSalidaRequest request, CancellationToken ct = default);

    /// <summary>Estado en vivo de cada entrega de la salida, para la pantalla que muestra su QR.</summary>
    Task<Result<SalidaChoferResponse>> ObtenerSalidaAsync(Guid tokenSalida, CancellationToken ct = default);

    /// <summary>La última entrega del envío (activa o no), o null si nunca se entregó a un chofer.</summary>
    Task<Result<EntregaChoferEstadoResponse?>> ObtenerEstadoAsync(int envioId, CancellationToken ct = default);

    /// <summary>
    /// Solo Transportación (o Tecnología/Global): pasa a otro chofer un envío en tránsito o con
    /// incidencia. Registra la incidencia, deja la entrega pendiente para el chofer nuevo y el
    /// anterior sigue respondiendo hasta que el nuevo confirme.
    /// </summary>
    Task<Result<EntregaChoferEstadoResponse>> CambiarChoferEnRutaAsync(int envioId, CambiarChoferEnRutaRequest request, CancellationToken ct = default);

    /// <summary>Lo mismo para varios envíos a la vez, al mismo chofer nuevo. Todo o nada.</summary>
    Task<Result<IReadOnlyList<EntregaChoferEstadoResponse>>> CambiarChoferEnLoteAsync(CambiarChoferEnLoteRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación registra un problema en el camino (el chofer avisó por teléfono): EN_TRANSITO →
    /// INCIDENCIA_TRANSPORTACION, con el mismo chofer. Luego decide: sigue, o cambia de chofer.
    /// </summary>
    Task<Result> ReportarIncidenciaEnRutaAsync(int envioId, ReportarIncidenciaRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lo que va en camino con un chofer interno: en tránsito, con incidencia, o pasando a otro
    /// chofer. Solo Transportación, Tecnología y Global.
    /// </summary>
    Task<Result<IReadOnlyList<EnvioEnRutaResponse>>> ListarEnRutaAsync(CancellationToken ct = default);

    /// <summary>Cierra la incidencia en ruta: el envío vuelve a EN_TRANSITO con el mismo chofer.</summary>
    Task<Result> ContinuarEnRutaAsync(int envioId, ContinuarEnRutaRequest request, CancellationToken ct = default);

    /// <summary>
    /// Quien entregó declara que el chofer se llevó el envío sin confirmar. Solo si el chofer escaneó
    /// el QR (hay constancia de que estuvo ahí); el envío queda en tránsito con TipoConfirmacion
    /// Declarada y el chofer ve un aviso para reconocerlo.
    /// </summary>
    Task<Result> DeclararRetiroAsync(int envioId, MotivoRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación confirma en nombre del chofer (sin batería, sin datos, sin usuario). No exige
    /// escaneo; queda el motivo.
    /// </summary>
    Task<Result> ConfirmarManualAsync(int envioId, MotivoRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación recibió en la sede un envío que trae un chofer que no puede marcarlo desde
    /// su teléfono (sin usuario, inactivo, sin batería). Cierra su custodia con el motivo y queda
    /// a nombre de quien lo registró. Solo envíos en tránsito hacia Tecnología.
    /// </summary>
    Task<Result> RegistrarEntregaEnSedeAsync(int envioId, MotivoRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación anula una entrega al chofer que quedó sin confirmar (el chofer escaneó y se
    /// fue sin confirmar ni rechazar, o un cambio en ruta ya no hace falta). El envío vuelve al
    /// estado de origen; en un cambio en ruta, al chofer anterior.
    /// </summary>
    Task<Result> AnularEntregaPendienteAsync(int envioId, MotivoRequest request, CancellationToken ct = default);

    /// <summary>
    /// Transportación deshace un "entregué en la filial" marcado por error: el envío vuelve a
    /// estar en camino con el mismo chofer.
    /// </summary>
    Task<Result> DeshacerEntregaEnFilialAsync(int envioId, MotivoRequest request, CancellationToken ct = default);

    /// <summary>Alertas marcadas por la revisión automática que siguen sin resolverse, en el alcance del usuario.</summary>
    Task<Result<IReadOnlyList<AlertaCustodiaResponse>>> ListarAlertasAbiertasAsync(CancellationToken ct = default);
}
