namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Transportación pasa a otro chofer un envío que ya está en camino (avería, accidente, salud…).
/// El chofer nuevo lo confirma verificando los equipos; hasta entonces responde el anterior.
/// </summary>
public sealed class CambiarChoferEnRutaRequest
{
    public int ChoferInternoId { get; init; }

    /// <summary>Ver TiposIncidencia: AVERIA, ACCIDENTE, SALUD u OTRO.</summary>
    public string Tipo { get; init; } = "";

    public string Motivo { get; init; } = "";
}

/// <summary>La incidencia se resolvió y el envío sigue con el mismo chofer.</summary>
public sealed class ContinuarEnRutaRequest
{
    public string Motivo { get; init; } = "";
}
