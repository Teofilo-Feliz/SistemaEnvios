using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Configuracion;

/// <summary>
/// Estado de la validación de tickets con GLPI. Lo lee cualquier usuario autenticado: quien crea
/// o edita envíos ve el aviso "apagada desde {Desde} por {CambiadoPor}".
/// </summary>
/// <param name="Tiempos">Esperas y frecuencias de la integración, editables desde esta sección.</param>
public sealed record EstadoGlpiResponse(
    bool Activa, DateTime? Desde, string? CambiadoPor, int TicketsSinValidar,
    IReadOnlyList<SistemaEnvios.Application.DTOs.Custodia.ParametroSistemaResponse>? Tiempos = null);

public sealed class CorregirTicketRequest
{
    public string NumeroTicket { get; init; } = "";
}

public sealed class CambiarInterruptorRequest
{
    public bool Activo { get; init; }
}

/// <param name="EnviosEnCurso">Envíos con transporte privado que aún no terminan: apagarlo no los detiene.</param>
public sealed record EstadoTransportePrivadoResponse(
    bool Existe, bool Activo, string? Nombre, int EnviosEnCurso, DateTime? FechaModificacion, string? ModificadoPor);

public sealed record TicketSinValidarResponse(
    int EnvioEquipoId,
    int EnvioId,
    string NumeroEnvio,
    string NumeroTicket,
    string? NumeroSerie,
    string? Marca,
    string? Modelo,
    string EstadoEnvio,
    DateTime FechaCreacion,
    string? MotivoRechazo);

/// <summary>Resultado de revalidar un ticket contra GLPI.</summary>
public sealed record RevalidacionTicketResponse(int EnvioEquipoId, string NumeroTicket, bool Validado, string? Motivo);

public sealed record CambioConfiguracionResponse(
    string Seccion,
    string Elemento,
    string? ValorAnterior,
    string? ValorNuevo,
    DateTime Fecha,
    string? Usuario);

public sealed class ConsultarHistorialConfiguracionRequest : ParametrosPagina
{
    /// <summary>Ver <c>SeccionesConfiguracion</c>. Vacío: todas.</summary>
    public string? Seccion { get; init; }
}

public sealed record TipoIncidenciaResponse(string Codigo, string Nombre, string Ambito, bool Activo, bool Sistema);

public sealed class ConsultarTiposIncidenciaRequest
{
    /// <summary>TRAMO o EQUIPO. Vacío: todos.</summary>
    public string? Ambito { get; init; }

    public bool SoloActivos { get; init; } = true;
}

public sealed class CrearTipoIncidenciaRequest
{
    public string Codigo { get; init; } = "";
    public string Nombre { get; init; } = "";
    public string Ambito { get; init; } = "";
}

public sealed class ActualizarTipoIncidenciaRequest
{
    public string Nombre { get; init; } = "";
}

/// <summary>
/// Las reglas que la interfaz necesita conocer (GET api/configuracion/reglas). Las lee cualquier
/// usuario autenticado; cambiarlas es del superadministrador, desde Configuración. El servidor
/// valida siempre con el valor vigente: esto es para avisar antes de enviar.
/// </summary>
/// <param name="MinCaracteresMotivo">Largo mínimo de un motivo o comentario obligatorio (el máximo es 500, fijo).</param>
/// <param name="MaxEnviosPorSalida">Envíos que caben en una salida del chofer.</param>
/// <param name="MaxEquiposPorAsignacion">Equipos que se asignan a una filial de una vez.</param>
/// <param name="SonidoNotificacionesActivo">Interruptor general del sonido de las notificaciones nuevas.</param>
/// <param name="DiasHistorialPorDefecto">
/// Días con que abren los historiales (Monitor de custodia, Trámite y Archivo): las pantallas mandan
/// las fechas, así que son ellas las que tienen que conocerlo.
/// </param>
/// <param name="PlanDiarioRequerido">
/// Interruptor del plan del día: encendido, la filial solo ve a los choferes de su ruta de hoy.
/// Apagado (o sin su fila en la base), todos los choferes activos.
/// </param>
public sealed record ReglasOperacionResponse(
    int MinCaracteresMotivo, int MaxEnviosPorSalida, int MaxEquiposPorAsignacion, bool SonidoNotificacionesActivo,
    int DiasHistorialPorDefecto, bool PlanDiarioRequerido = false);
