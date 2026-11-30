namespace SistemaEnvios.Domain.Constants;

/// <summary>
/// Los tipos de incidencia de sistema: los que el código referencia por su código. El catálogo
/// completo (con los que cree el Global) vive en la tabla TiposIncidencia; estos se siembran ahí
/// marcados como de sistema y no se pueden borrar ni cambiar de código o ámbito.
/// </summary>
public static class TiposIncidencia
{
    public const string Averia = "AVERIA";
    public const string Accidente = "ACCIDENTE";
    public const string Salud = "SALUD";
    public const string Faltante = "FALTANTE";
    public const string Dano = "DANO";
    /// <summary>El equipo llegó pero le falta una pieza o accesorio (fuente, cargador, cable).</summary>
    public const string Incompleto = "INCOMPLETO";
    public const string Otro = "OTRO";

    /// <summary>Los de sistema con su nombre y ámbito iniciales (igual que los scripts de la base).</summary>
    public static readonly (string Codigo, string Nombre, string Ambito)[] DeSistema =
    [
        (Averia, "Avería del vehículo", AmbitosIncidencia.Tramo),
        (Accidente, "Accidente", AmbitosIncidencia.Tramo),
        (Salud, "Salud del chofer", AmbitosIncidencia.Tramo),
        (Otro, "Otro", AmbitosIncidencia.Tramo),
        (Faltante, "Faltan equipos", AmbitosIncidencia.Equipo),
        (Dano, "Equipos dañados", AmbitosIncidencia.Equipo),
        (Incompleto, "Equipo incompleto", AmbitosIncidencia.Equipo),
    ];
}
