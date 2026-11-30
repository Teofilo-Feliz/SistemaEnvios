using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.Interfaces.Services;

public interface ICasoEquipoService
{
    /// <summary>Caso abierto del equipo, o null si no tiene: entonces el movimiento estrena ticket.</summary>
    Task<CasoAbiertoResponse?> BuscarAbiertoAsync(int equipoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// BuscarAbiertoAsync para varios equipos con un número fijo de consultas. Trae una entrada por
    /// equipo pedido: null si no tiene caso abierto.
    /// </summary>
    Task<IReadOnlyDictionary<int, CasoAbiertoResponse?>> BuscarAbiertosAsync(
        IReadOnlyCollection<int> equipoIds, CancellationToken cancellationToken = default);

    /// <summary>Sella el cierre en el movimiento de apertura. Idempotente: gana el primer motivo.</summary>
    Task<Result> CerrarAsync(int envioEquipoAperturaId, string motivo, Guid usuarioId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Caso abierto de un equipo, para que la pantalla de envío herede el ticket. A diferencia
    /// de BuscarAbiertoAsync —que es de uso interno— esta respeta el alcance, porque expone el
    /// ticket de una filial a quien lo consulta.
    /// </summary>
    Task<Result<CasoAbiertoResponse?>> ConsultarDeEquipoAsync(int equipoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lo que Tecnología puede mandar a una filial: equipos activos asignados a una filial,
    /// físicamente en Tecnología y libres, cada uno con el ticket de su caso abierto (null si no
    /// tiene).
    /// </summary>
    /// <remarks>
    /// Un equipo sin filial asignada no sale por aquí: se asigna por «Asignar a filial» en el
    /// módulo de Equipos.
    /// </remarks>
    Task<Result<PaginaResponse<EquipoEnTecnologiaResponse>>> ListarEquiposEnTecnologiaAsync(
        ConsultarEquiposEnTecnologiaRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Los equipos de la filial del usuario que salieron y no han vuelto (caso abierto), con el
    /// estado en que van. Son los mismos que cuenta el tablero de la filial como "fuera".
    /// </summary>
    Task<Result<PaginaResponse<EquipoFueraDeFilialResponse>>> ListarFueraDeMiFilialAsync(
        ConsultarEquiposFueraRequest request, CancellationToken cancellationToken = default);
}
