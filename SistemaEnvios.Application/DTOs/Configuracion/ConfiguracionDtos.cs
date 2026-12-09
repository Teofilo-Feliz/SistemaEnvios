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
/// <param name="SegActualizacionPantallas">
/// Cada cuántos segundos las pantallas abiertas vuelven a pedir sus datos. Sin su fila en la base,
/// los 30 s de siempre.
/// </param>
public sealed record ReglasOperacionResponse(
    int MinCaracteresMotivo, int MaxEnviosPorSalida, int MaxEquiposPorAsignacion, bool SonidoNotificacionesActivo,
    int DiasHistorialPorDefecto, bool PlanDiarioRequerido = false, int SegActualizacionPantallas = 30)
{
    /// <summary>
    /// Los tipos de aviso que el Global calló (TiposAviso.Suena = 0): un aviso nuevo de uno de estos
    /// tipos no hace sonar la campana. Todo lo demás suena (con <see cref="SonidoNotificacionesActivo"/>
    /// encendido), también un tipo que no está en la tabla (un aviso nuevo que se olvidó sembrar).
    /// <b>null o vacía = suenan todos</b>; null cuando el servidor no pudo leer la tabla (p. ej. el
    /// código se publicó antes que su script), y la campana suena como antes.
    /// </summary>
    public IReadOnlyList<string>? TiposQueNoSuenan { get; init; }

    // Una lista se compara por su contenido, no por la instancia (la igualdad de un record
    // compararía la referencia). null y vacía dicen lo mismo (suenan todos): son iguales.
    public bool Equals(ReglasOperacionResponse? otro) =>
        otro is not null
        && MinCaracteresMotivo == otro.MinCaracteresMotivo && MaxEnviosPorSalida == otro.MaxEnviosPorSalida
        && MaxEquiposPorAsignacion == otro.MaxEquiposPorAsignacion && SonidoNotificacionesActivo == otro.SonidoNotificacionesActivo
        && DiasHistorialPorDefecto == otro.DiasHistorialPorDefecto && PlanDiarioRequerido == otro.PlanDiarioRequerido
        && SegActualizacionPantallas == otro.SegActualizacionPantallas
        && (TiposQueNoSuenan ?? []).SequenceEqual(otro.TiposQueNoSuenan ?? []);

    public override int GetHashCode() =>
        HashCode.Combine(MinCaracteresMotivo, MaxEnviosPorSalida, MaxEquiposPorAsignacion, SonidoNotificacionesActivo,
            DiasHistorialPorDefecto, PlanDiarioRequerido, SegActualizacionPantallas, TiposQueNoSuenan?.Count ?? 0);
}

/// <summary>Sección Días laborables (GET api/configuracion/calendario): lo guardado en la base.</summary>
/// <param name="DiasLaborables">Máscara: bit 0 = lunes … bit 6 = domingo (lunes a sábado = 63).</param>
/// <param name="SoloTiempoLaboral">Interruptor "Las alertas cuentan solo días laborables".</param>
/// <param name="Feriados">Ordenados por fecha.</param>
public sealed record CalendarioLaboralResponse(int DiasLaborables, bool SoloTiempoLaboral, IReadOnlyList<DiaFeriadoResponse> Feriados);

public sealed record DiaFeriadoResponse(int DiaFeriadoId, DateOnly Fecha, string Nombre);

public sealed class CambiarDiasLaborablesRequest
{
    public int DiasLaborables { get; init; }
}

/// <summary>Agregar un feriado o cambiarle la fecha o el nombre.</summary>
public sealed class GuardarDiaFeriadoRequest
{
    public DateOnly? Fecha { get; init; }
    public string Nombre { get; init; } = "";
}
