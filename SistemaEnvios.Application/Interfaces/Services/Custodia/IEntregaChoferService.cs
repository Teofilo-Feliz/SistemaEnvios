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

    /// <summary>La última entrega del envío (activa o no), o null si nunca se entregó a un chofer.</summary>
    Task<Result<EntregaChoferEstadoResponse?>> ObtenerEstadoAsync(int envioId, CancellationToken ct = default);

    /// <summary>
    /// Solo Transportación (o Tecnología/Global): pasa a otro chofer un envío en tránsito o con
    /// incidencia. Registra la incidencia, deja la entrega pendiente para el chofer nuevo y el
    /// anterior sigue respondiendo hasta que el nuevo confirme.
    /// </summary>
    Task<Result<EntregaChoferEstadoResponse>> CambiarChoferEnRutaAsync(int envioId, CambiarChoferEnRutaRequest request, CancellationToken ct = default);

    /// <summary>Cierra la incidencia en ruta: el envío vuelve a EN_TRANSITO con el mismo chofer.</summary>
    Task<Result> ContinuarEnRutaAsync(int envioId, ContinuarEnRutaRequest request, CancellationToken ct = default);
}
