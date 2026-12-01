namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Resultado de una recogida.</summary>
/// <param name="Recogidos">
/// Números de los envíos que pasaron a Trámite y Archivo: todos los del lote, aunque les falten equipos.
/// </param>
public sealed record RecogerResponse(IReadOnlyList<string> Recogidos);
