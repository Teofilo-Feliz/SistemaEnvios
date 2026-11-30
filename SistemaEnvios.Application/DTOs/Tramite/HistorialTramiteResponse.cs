namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Lo que el usuario recogió y entregó, agrupado por día (hora de República Dominicana).</summary>
public sealed record HistorialTramiteResponse(IReadOnlyList<DiaHistorialTramite> Dias);

public sealed record DiaHistorialTramite(DateOnly Fecha, IReadOnlyList<MovimientoTramite> Movimientos);

/// <param name="Accion">"RECOGIDO", "ENTREGADO" o "ENTREGADO_EN_NOMBRE".</param>
/// <param name="Equipos">Cantidad de equipos del movimiento.</param>
public sealed record MovimientoTramite(string NumeroEnvio, string Filial, string Accion, DateTime Fecha, int Equipos);
