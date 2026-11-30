using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Equipos;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Los movimientos del inventario que gobierna Tecnología. Cada uno deja su fila de historial y su
/// pendiente para GLPI en el mismo guardado.
/// </summary>
public interface IInventarioEquipoService
{
    /// <summary>
    /// Asigna los equipos a la filial y crea el envío que los lleva, todo o nada. Solo Tecnología,
    /// con los equipos activos, físicamente en Tecnología, libres y en la misma ubicación. Al
    /// reasignar (ya eran de otra filial) exige motivo y cierra el caso que tuvieran abierto.
    /// Vacía el ChangeTracker del contexto al empezar (cada intento relee los equipos); no llamar
    /// con cambios pendientes seguidos.
    /// </summary>
    Task<Result<EnvioResponse>> AsignarAsync(AsignarEquiposRequest r, CancellationToken ct);

    /// <summary>
    /// Deja el equipo sin filial. Solo Tecnología, con el equipo físicamente en Tecnología y libre;
    /// cierra el caso abierto, si lo hay.
    /// </summary>
    Task<Result> QuitarDeFilialAsync(int equipoId, RetirarEquipoRequest r, CancellationToken ct);

    /// <summary>
    /// Saca el equipo del inventario activo (y de su filial, si tenía). Mismas condiciones que
    /// <see cref="QuitarDeFilialAsync"/>.
    /// </summary>
    Task<Result> DarDeBajaAsync(int equipoId, RetirarEquipoRequest r, CancellationToken ct);

    /// <summary>Historial de asignación del equipo, lo último primero. Mismo alcance que su ficha.</summary>
    Task<Result<PaginaResponse<AsignacionEquipoResponse>>> ListarAsignacionesAsync(
        int equipoId, ParametrosPaginaSimple p, CancellationToken ct);
}
