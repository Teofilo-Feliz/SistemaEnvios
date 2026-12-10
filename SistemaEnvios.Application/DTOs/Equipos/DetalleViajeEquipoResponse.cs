using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Equipos;

/// <summary>
/// Cómo viajó un equipo en un envío: lo que pasó con él y no con el envío entero. Es la ventana
/// del historial de viajes de la ficha del equipo, para diagnosticarlo sin abrir cada pantalla.
/// </summary>
/// <param name="Observaciones">La nota con que salió (el sistema no guarda otra "condición").</param>
/// <param name="Recepcion">Cómo lo verificó quien lo recibió en el destino; null si aún no se recibe.</param>
/// <param name="Incidencias">Las de este equipo en este envío (faltante, dañado, incompleto…), en orden.</param>
/// <param name="Movimientos">
/// Lo que se hizo con el equipo en el inventario durante este viaje y hasta el siguiente:
/// asignarlo a una filial, quitarlo de ella o descartarlo.
/// </param>
/// <param name="Recorrido">Los pasos del envío (estados y custodia), los mismos de su línea de tiempo.</param>
public sealed record DetalleViajeEquipoResponse(
    int EnvioId,
    string NumeroEnvio,
    DateTime Fecha,
    string Origen,
    string Destino,
    string EstadoNombre,
    string CreadoPor,
    string Observaciones,
    TicketViajeEquipo Ticket,
    RecepcionViajeEquipo? Recepcion,
    IReadOnlyList<IncidenciaViajeEquipo> Incidencias,
    IReadOnlyList<MovimientoViajeEquipo> Movimientos,
    IReadOnlyList<LineaDeTiempoItem> Recorrido);

/// <summary>
/// El ticket del caso. Un viaje de vuelta hereda el ticket del que lo abrió: el cierre del caso y
/// la validación en GLPI son de ese viaje de apertura.
/// </summary>
/// <param name="AbiertoEnEnvio">Número del envío que abrió el caso; null si lo abrió este.</param>
/// <param name="ValidadoEnGlpi">false si entró sin validar en GLPI (la validación estaba apagada).</param>
/// <param name="MotivoRechazo">Por qué GLPI lo rechazó al revisarlo después, si lo hizo.</param>
public sealed record TicketViajeEquipo(
    string Numero,
    bool EsAperturaDeCaso,
    string? AbiertoEnEnvio,
    string? Solicitante,
    bool ValidadoEnGlpi,
    string? MotivoRechazo,
    DateTime? FechaCierreCaso,
    string? MotivoCierreCaso);

/// <param name="Estado">Pendiente, Verificado o VerificadoConIncidencia.</param>
/// <param name="Tecnico">El técnico asignado a la recepción, si lo hubo (Tecnología).</param>
public sealed record RecepcionViajeEquipo(
    EstadoRecepcionEquipoEnum Estado,
    DateTime? FechaVerificacion,
    string? VerificadoPor,
    string? Observaciones,
    string? Tecnico);

public sealed record IncidenciaViajeEquipo(
    DateTime Fecha,
    string? Tipo,
    string? TipoNombre,
    string Descripcion,
    string Usuario);

public sealed record MovimientoViajeEquipo(
    DateTime Fecha,
    AccionInventarioEnum Accion,
    string? Anterior,
    string? Nueva,
    string? Motivo,
    string? NumeroEnvio,
    string Usuario);
