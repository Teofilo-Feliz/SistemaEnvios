namespace SistemaEnvios.Domain.Constants;

/// <summary>
/// Dónde se puede usar un tipo de incidencia. El código decide qué hace cada ámbito; el catálogo
/// <c>TiposIncidencia</c> decide qué tipos hay en cada uno.
/// </summary>
public static class AmbitosIncidencia
{
    /// <summary>Del tramo: el problema es del viaje (cambio de chofer en ruta, avería, accidente...).</summary>
    public const string Tramo = "TRAMO";

    /// <summary>Por equipo: el problema es de equipos concretos (faltan, llegaron dañados).</summary>
    public const string Equipo = "EQUIPO";

    public static readonly string[] Todos = [Tramo, Equipo];

    public static string Nombre(string ambito) => ambito switch
    {
        Tramo => "Del tramo",
        Equipo => "Por equipo",
        _ => ambito
    };
}
