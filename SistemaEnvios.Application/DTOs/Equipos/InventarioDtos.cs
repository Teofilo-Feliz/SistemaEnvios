using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Equipos;

/// <summary>Quitar de la filial o descartar: un motivo de la lista fijada y, si hace falta, el detalle.</summary>
public sealed record RetirarEquipoRequest(string Motivo, string? Detalle);

/// <summary>Una fila del historial de asignación del equipo (AsignacionesEquipo).</summary>
/// <param name="Anterior">Filial asignada antes del movimiento; null = sin filial.</param>
/// <param name="Nueva">Filial asignada después del movimiento; null = sin filial.</param>
/// <param name="Usuario">Nombre de quien lo hizo, si está en UsuariosReferencia.</param>
public sealed record AsignacionEquipoResponse(
    DateTime Fecha,
    AccionInventarioEnum Accion,
    string? Anterior,
    string? Nueva,
    string? Motivo,
    string? NumeroEnvio,
    string? Usuario);

/// <summary>Las listas cerradas de motivos. La pantalla las muestra tal cual.</summary>
public static class MotivosInventario
{
    public static readonly IReadOnlyList<string> QuitarDeFilial =
    [
        "Retenido en Tecnología",
        "Reemplazado por otro equipo",
        "Se reasigna a otra filial"
    ];

    public static readonly IReadOnlyList<string> Baja =
    [
        "Dañado sin reparación",
        "Obsoleto",
        "Robado o extraviado",
        "Otro"
    ];

    /// <summary>"Otro" no dice nada por sí solo: exige el detalle.</summary>
    public const string Otro = "Otro";
}

/// <summary>
/// Asignar equipos a una filial: Tecnología los asigna y los manda en un mismo envío. Si alguno ya
/// era de otra filial es una reasignación y el motivo es obligatorio.
/// </summary>
public sealed record AsignarEquiposRequest(int FilialId, string? Motivo, IReadOnlyList<EquipoAAsignar> Equipos);

/// <summary>Un equipo a asignar y el ticket que abre su caso en el envío.</summary>
public sealed record EquipoAAsignar(int EquipoId, string NumeroTicket);
