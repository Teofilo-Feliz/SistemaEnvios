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

/// <summary>
/// Varios envíos pasan juntos al mismo chofer nuevo (se dañó el camión con todo dentro). Todo o
/// nada: si uno no se puede, no cambia ninguno.
/// </summary>
public sealed class CambiarChoferEnLoteRequest
{
    public IReadOnlyList<int> EnvioIds { get; init; } = [];
    public int ChoferInternoId { get; init; }

    /// <summary>Ver TiposIncidencia: AVERIA, ACCIDENTE, SALUD u OTRO.</summary>
    public string Tipo { get; init; } = "";

    public string Motivo { get; init; } = "";
}

/// <summary>
/// Un problema en el camino, lo reporte el chofer o Transportación. FALTANTE y DANO exigen indicar
/// los equipos: cada uno lleva su propia incidencia además de la general.
/// </summary>
public sealed class ReportarIncidenciaRequest
{
    /// <summary>AVERIA, ACCIDENTE, SALUD, FALTANTE, DANO u OTRO.</summary>
    public string Tipo { get; init; } = "";
    public string Descripcion { get; init; } = "";
    public IReadOnlyList<int> EnvioEquipoIds { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <summary>Un envío en camino, para la vista "Envíos en ruta" de Transportación.</summary>
/// <param name="ChoferActual">Quien responde ahora: en un cambio de chofer, el anterior hasta que el nuevo confirme.</param>
/// <param name="Desde">Desde cuándo lo tiene el chofer actual.</param>
/// <param name="ChoferEnEspera">El chofer nuevo que todavía no confirma, si hay un cambio en curso.</param>
/// <param name="Semaforo">Tiempo objetivo de la etapa: "ATENCION", "ATRASADO" o null (a tiempo o sin tiempos).</param>
/// <param name="HorasEnEtapa">Horas enteras desde la última entrada al estado actual (laborales si el interruptor está encendido).</param>
public sealed record EnvioEnRutaResponse(
    int EnvioId, string NumeroEnvio, Domain.Enums.DireccionEnvioEnum Direccion, string Origen, string Destino,
    string EstadoCodigo, int ChoferActualId, string ChoferActual, DateTime? Desde,
    string? ChoferEnEspera, Guid? TokenQrEnEspera,
    string? TipoUltimaIncidencia, string? UltimaIncidencia, DateTime? FechaUltimaIncidencia,
    string? Semaforo = null, int? HorasEnEtapa = null);
