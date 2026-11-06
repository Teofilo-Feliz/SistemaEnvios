namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Catálogo de tipos de incidencia. Los de sistema (los seis originales) los referencia el código:
/// se pueden renombrar y desactivar, pero no borrar ni cambiar su código ni su ámbito.
/// </summary>
public sealed class TipoIncidencia : AuditoriaEntitie
{
    public string Codigo { get; set; } = null!;
    public string Nombre { get; set; } = null!;

    /// <summary>Ver <see cref="Constants.AmbitosIncidencia"/>.</summary>
    public string Ambito { get; set; } = null!;

    public bool Activo { get; set; }
    public bool Sistema { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
