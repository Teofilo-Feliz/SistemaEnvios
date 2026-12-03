namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Lo que el usuario recogió y entregó, agrupado por día (hora de República Dominicana).</summary>
public sealed record HistorialTramiteResponse(IReadOnlyList<DiaHistorialTramite> Dias);

public sealed record DiaHistorialTramite(DateOnly Fecha, IReadOnlyList<MovimientoTramite> Movimientos);

/// <param name="Accion">"RECOGIDO", "ENTREGADO" o "ENTREGADO_EN_NOMBRE".</param>
/// <param name="Equipos">Cantidad de equipos del movimiento.</param>
/// <param name="Usuario">Quién lo hizo: lo que distingue las filas cuando Global ve el historial de todos.</param>
public sealed record MovimientoTramite(string NumeroEnvio, string Filial, string Accion, DateTime Fecha, int Equipos, string Usuario = "");

/// <summary>Un usuario de Trámite y Archivo para el filtro del historial que consulta Global.</summary>
public sealed record UsuarioDelHistorialTramite(Guid UsuarioId, string Nombre);
