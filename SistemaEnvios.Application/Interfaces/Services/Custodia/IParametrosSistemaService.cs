using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>Los tiempos de alertas y vencimientos de la custodia, editables por el superadministrador.</summary>
public interface IParametrosSistemaService
{
    /// <summary>
    /// El valor vigente. Lanza <see cref="InvalidOperationException"/> si el código no existe: eso
    /// es un despliegue incompleto (falta el script de la base), no un error del usuario.
    /// </summary>
    Task<int> ObtenerValorAsync(string codigo, CancellationToken ct = default);

    /// <summary>Los tiempos de las alertas (lista cerrada <c>DeAlertas</c>): los de otras secciones tienen la suya.</summary>
    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarAsync(CancellationToken ct = default);

    /// <summary>
    /// Los vencimientos de los códigos (sección Códigos QR de Configuración), en minutos, en el orden
    /// del flujo: QR del chofer, código en la sede, código en Tecnología. Solo el perfil Global.
    /// </summary>
    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarCodigosQrAsync(CancellationToken ct = default);

    /// <summary>
    /// Sección Límites de operación: máximo de envíos por salida, de equipos por asignación, largo
    /// mínimo de los motivos y días del historial por omisión, en ese orden. Solo el perfil Global.
    /// </summary>
    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarLimitesAsync(CancellationToken ct = default);

    /// <summary>Sección Notificaciones: el interruptor general del sonido (0 o 1). Solo el perfil Global.</summary>
    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarNotificacionesAsync(CancellationToken ct = default);

    /// <summary>
    /// Sección Plan del día: el interruptor <c>PLAN_DIARIO_REQUERIDO</c> (0 o 1). Lista vacía si
    /// falta su fila (no se corrió el script): entonces vale apagado. Solo el perfil Global.
    /// </summary>
    Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarPlanDiarioAsync(CancellationToken ct = default);

    /// <summary>Cambia el valor dentro de [Minimo, Maximo] y deja historial (anterior, nuevo, quién, cuándo).</summary>
    Task<Result> ActualizarAsync(string codigo, ActualizarParametroRequest request, CancellationToken ct = default);
}
