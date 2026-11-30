namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Resultado de una recogida.</summary>
/// <param name="Recogidos">Números de los envíos que pasaron a Trámite y Archivo.</param>
/// <param name="SinEquiposParaRecoger">
/// Números de los envíos donde faltaron todos los equipos: quedan en Transportación con sus incidencias.
/// </param>
public sealed record RecogerResponse(IReadOnlyList<string> Recogidos, IReadOnlyList<string> SinEquiposParaRecoger);
