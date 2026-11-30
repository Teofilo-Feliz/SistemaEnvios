using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Casos;

/// <summary>
/// Un equipo que hoy está en Tecnología, asignado a una filial, listo para enviársele.
/// </summary>
/// <remarks>
/// <see cref="FilialId"/> es la filial asignada (<c>Equipo.UbicacionAsignadaId</c>).
/// <see cref="NumeroTicket"/> es el del caso abierto; null si no tiene, y entonces el formulario
/// pide uno nuevo. Lo que no tiene filial asignada no sale por aquí: se asigna por «Asignar a
/// filial».
///
/// El nombre de la filial no viaja: el formulario ya tiene cargada la lista de ubicaciones para
/// el desplegable de destino y lo resuelve de ahí.
/// </remarks>
public sealed record EquipoEnTecnologiaResponse(
    int EquipoId,
    string? NumeroSerie,
    string? CodigoActivo,
    string Marca,
    string Modelo,
    int TipoEquipoId,
    string? NumeroTicket,
    int FilialId);

/// <summary>
/// Filtro del inventario de Tecnología para armar un envío.
/// </summary>
/// <remarks>
/// Sin <see cref="FilialId"/> devuelve lo de todas las filiales, que es lo que se ve mientras
/// nadie ha elegido destino todavía.
/// </remarks>
public sealed class ConsultarEquiposEnTecnologiaRequest : ParametrosPagina
{
    /// <summary>Busca por serial, código de activo, marca, modelo o número de ticket.</summary>
    public string? Search { get; init; }

    public int? FilialId { get; init; }

    /// <summary>Al editar un envío, sus propios equipos sí se ofrecen.</summary>
    public int? ExceptoEnvioId { get; init; }
}
