namespace SistemaEnvios.Application.DTOs.Envios;

public sealed record EnvioEquipoResponse(
    int EnvioEquipoId,
    int EnvioId,
    int EquipoId,
    string NumeroTicket,
    Guid UsuarioSolicitanteId,
    string Observaciones,
    /// <summary>
    /// Movimiento que abrió el caso, o null si este lo abre. La pantalla lo usa para saber que
    /// el ticket viene heredado y no debe validarlo ni dejar que lo cambien.
    /// </summary>
    int? EnvioEquipoOrigenId,
    /// <summary>
    /// Se reportó como faltante en el camino (cambio de chofer). La recepción lo muestra así y no
    /// lo da por conforme sin una explicación.
    /// </summary>
    bool ReportadoFaltante = false,
    /// <summary>
    /// El ticket entró sin consultar GLPI (validación apagada desde Configuración) y aún no se
    /// revalidó. El detalle del envío lo muestra.
    /// </summary>
    bool TicketSinValidar = false,
    /// <summary>
    /// Se reportó dañado antes de llegar (Trámite y Archivo al recoger, o un problema en el
    /// camino). La recepción lo arranca con incidencia para que no se dé por bueno de rutina.
    /// </summary>
    bool ReportadoDanado = false,
    /// <summary>
    /// Trámite y Archivo lo recogió incompleto (le faltaba la fuente, el cargador…): la descripción
    /// de esa incidencia, o null. El equipo sí viajó; la recepción lo arranca con incidencia y dice
    /// qué le falta.
    /// </summary>
    string? DetalleIncompleto = null);
