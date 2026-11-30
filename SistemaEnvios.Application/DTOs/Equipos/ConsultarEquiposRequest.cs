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
    /// El filtro avanzado de la pantalla de Equipos, completo (reglas, grupos, Y/O), en JSON. Lo
    /// interpreta FiltroAvanzadoEquipos; se suma al alcance del usuario, nunca lo amplía.
    /// </summary>
    public string? Filtro { get; init; }

    /// <summary>
    /// Para una filial: además de lo que tiene en el local, sus equipos que están fuera (caso
    /// abierto). Lo pide la pantalla de Equipos; armar un envío no, porque solo se manda lo que está ahí.
    /// </summary>
    public bool IncluirFueraDeFilial { get; init; }

    /// <summary>
    /// Para armar un envío: quita también lo que sigue en el local pero ya va en otro envío
    /// activo. La lista de la filial sí los muestra (están ahí), pero elegirlos solo lleva al
    /// rechazo "ya pertenece a otro envío activo".
    /// </summary>
    public bool SoloDisponibles { get; init; }

    /// <summary>Con <see cref="SoloDisponibles"/>: al editar un envío, sus propios equipos sí se ofrecen.</summary>
    public int? ExceptoEnvioId { get; init; }

    /// <summary>Solo los asignados a esta filial (<c>Equipo.UbicacionAsignadaId</c>).</summary>
    public int? UbicacionAsignadaId { get; init; }

    /// <summary>Solo los que no están asignados a ninguna filial.</summary>
    public bool SinFilial { get; init; }

    /// <summary>
    /// Solo los que están físicamente en Tecnología y libres (sin reserva en ningún envío): los que
    /// se pueden asignar a una filial, quitar de ella o descartar.
    /// </summary>
    public bool SoloEnTecnologia { get; init; }

    /// <summary>
    /// Por omisión la lista oculta los descartados; con esto se muestran. Para armar un envío
    /// (<see cref="SoloDisponibles"/>) nunca se ofrecen.
    /// </summary>
    public bool IncluirDadosDeBaja { get; init; }
}
