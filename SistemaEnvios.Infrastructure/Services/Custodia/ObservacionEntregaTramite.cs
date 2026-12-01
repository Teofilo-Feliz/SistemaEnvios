namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// El texto de la entrega de Trámite y Archivo en Tecnología (evento ENTREGA_TECNOLOGIA_TRAMITE e
/// historial). Vive en un solo sitio porque Tecnología lo vuelve a leer: de "en nombre de" saca
/// quién estuvo de verdad frente a soporte, con el nombre que tenía al entregar.
/// </summary>
internal static class ObservacionEntregaTramite
{
    private const string Prefijo = "Entregado en Tecnología por ";

    /// <summary>"Entregué en Tecnología" sobre lo propio.</summary>
    public static string Propia(string quien) => $"{Prefijo}{quien} (Trámite y Archivo).";

    /// <summary>Un compañero entrega lo que recogió <paramref name="dueno"/>.</summary>
    public static string EnNombre(string quien, string dueno, string motivo) =>
        $"{Prefijo}{quien} en nombre de {dueno}: {motivo}";

    /// <summary>
    /// Quien entregó en nombre de <paramref name="dueno"/>, leído de la observación que dejó
    /// <see cref="EnNombre"/>; null si no tiene esa forma.
    /// </summary>
    public static string? QuienEnNombre(string? observacion, string dueno)
    {
        if (observacion is null || !observacion.StartsWith(Prefijo, StringComparison.Ordinal)) return null;
        var fin = observacion.IndexOf($" en nombre de {dueno}: ", StringComparison.Ordinal);
        if (fin <= Prefijo.Length) return null;
        var nombre = observacion[Prefijo.Length..fin].Trim();
        return nombre.Length == 0 ? null : nombre;
    }
}
