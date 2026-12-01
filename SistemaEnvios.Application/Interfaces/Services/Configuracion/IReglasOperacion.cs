using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// Las reglas de la operación que el superadministrador ajusta en Configuración (Límites de
/// operación y Notificaciones) y que también necesitan saber el resto de usuarios y los
/// validadores. Cada valor sale de ParametrosSistema; si falta su fila, el que tenía fijo el código
/// (<see cref="SistemaEnvios.Domain.Constants.ParametrosSistemaPorOmision"/>).
/// </summary>
/// <remarks>
/// Vive por petición: lee la base la primera vez que se le pide un valor y lo recuerda hasta el
/// final de la petición. Un lote con muchos comentarios se valida con una sola consulta, y todo el
/// lote con el mismo mínimo.
/// </remarks>
public interface IReglasOperacion
{
    /// <summary>Largo mínimo vigente de los motivos y comentarios obligatorios (el máximo, 500, es fijo).</summary>
    Task<int> MinCaracteresMotivoAsync(CancellationToken ct = default);

    /// <summary>Lo que la interfaz necesita conocer para avisar antes de enviar. Cualquier usuario autenticado.</summary>
    Task<ReglasOperacionResponse> ObtenerAsync(CancellationToken ct = default);
}
