using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Equipos;

/// <summary>
/// Filtro del inventario. Los criterios se aplican dentro de la consulta y no sobre una lista ya
/// traída: el inventario es 34 filiales por todos sus equipos, y filtrar en el navegador implica
/// haberlo descargado completo primero.
/// </summary>
public sealed class ConsultarEquiposRequest : ParametrosPagina
{
    /// <summary>Busca por serial, código de activo, marca o modelo.</summary>
    public string? Search { get; init; }
    public int? TipoEquipoId { get; init; }
    public int? UbicacionActualId { get; init; }

    /// <summary>
    /// Para armar un envío: quita también lo que sigue en el local pero ya va en otro envío
    /// activo. La lista de la filial sí los muestra (están ahí), pero elegirlos solo lleva al
    /// rechazo "ya pertenece a otro envío activo".
    /// </summary>
    public bool SoloDisponibles { get; init; }

    /// <summary>Con <see cref="SoloDisponibles"/>: al editar un envío, sus propios equipos sí se ofrecen.</summary>
    public int? ExceptoEnvioId { get; init; }
}
