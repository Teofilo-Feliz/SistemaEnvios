namespace SistemaEnvios.Domain.Constants;

/// <summary>Clasificación de una incidencia. Las de recepción anteriores quedan sin tipo.</summary>
public static class TiposIncidencia
{
    public const string Averia = "AVERIA";
    public const string Accidente = "ACCIDENTE";
    public const string Salud = "SALUD";
    public const string Faltante = "FALTANTE";
    public const string Dano = "DANO";
    public const string Otro = "OTRO";

    public static readonly string[] Todos = [Averia, Accidente, Salud, Faltante, Dano, Otro];
}
