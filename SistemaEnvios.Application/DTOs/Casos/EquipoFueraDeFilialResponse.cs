using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Casos;

/// <summary>
/// Un equipo de la filial que salió y todavía no volvió (caso abierto). Trae dónde va: el envío
/// de su movimiento más reciente y el estado de ese envío.
/// </summary>
/// <remarks>
/// EstadoNombre, como en el historial del equipo: si ese envío ya terminó, el nombre que tenía su
/// estado final cuando llegó; si sigue en curso, el nombre vigente de su estado actual.
/// </remarks>
public sealed record EquipoFueraDeFilialResponse(
    int EquipoId,
    string? NumeroSerie,
    string? CodigoActivo,
    string Marca,
    string Modelo,
    string TipoEquipo,
    string NumeroTicket,
    DateTime FechaSalida,
    int DiasFuera,
    int EnvioId,
    string NumeroEnvio,
    string EstadoCodigo,
    string EstadoNombre,
    int Direccion);

public sealed class ConsultarEquiposFueraRequest : ParametrosPagina
{
    /// <summary>
    /// El filtro avanzado de la pantalla, completo (reglas, grupos, Y/O), en JSON. Lo interpreta
    /// FiltroAvanzadoCasos; se suma a "los de mi filial", nunca lo amplía.
    /// </summary>
    public string? Filtro { get; init; }
}
