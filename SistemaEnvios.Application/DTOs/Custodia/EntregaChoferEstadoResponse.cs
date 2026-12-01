using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Lo que ve quien entrega mientras muestra el QR: si el chofer ya escaneó, si confirmó, o por
/// qué rechazó. La pantalla lo consulta cada pocos segundos.
/// </summary>
/// <param name="ChoferVinculado">False si el chofer no tiene usuario: no podrá confirmar desde su flota.</param>
public sealed record EntregaChoferEstadoResponse(
    int AsignacionChoferId,
    int EnvioId,
    string NumeroEnvio,
    int ChoferInternoId,
    string NombreChofer,
    bool ChoferVinculado,
    Guid TokenQr,
    ResultadoAsignacionChoferEnum Resultado,
    DateTime FechaEntrega,
    DateTime? FechaPrimerEscaneo,
    DateTime? FechaConfirmacion,
    int EquiposTotales,
    string? Motivo,
    // Cuándo terminó la entrega (rechazo, vencimiento, reemplazo); null mientras sigue.
    DateTime? FechaFin = null,
    // Solo en un cambio de chofer en ruta: el chofer que tiene el envío hasta que el nuevo confirme.
    int? EntregadoPorChoferInternoId = null,
    // Quién dio fe de que el chofer tiene los equipos: él, Transportación (manual) o quien entregó (declarada).
    TipoConfirmacionChoferEnum? TipoConfirmacion = null,
    // Cuándo vence el QR si nadie lo escanea (VenceQr, MIN_VENCIMIENTO_QR_CHOFER). Null si ya se escaneó —un QR
    // escaneado no vence por tiempo— o si la entrega ya no está pendiente.
    DateTime? FechaVencimiento = null);
