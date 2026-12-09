namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un área que recibe un tipo de aviso: TECNOLOGIA, TRANSPORTACION, TRAMITE, FILIAL (la filial del
/// envío) o GLOBAL (los avisos que hoy solo ve el Global; no es columna ni se puede apagar).
/// </summary>
public sealed class TipoAvisoDestino
{
    public string Codigo { get; set; } = null!;
    public string Rol { get; set; } = null!;
    public bool Activo { get; set; }

    /// <summary>
    /// El código ya emite el aviso a esta área (lo sembrado). Un área de origen apagada pierde sus
    /// filas; una activa no se toca, aunque el código no la haya emitido en un caso concreto. Solo
    /// las que no son de origen reciben una copia.
    /// </summary>
    public bool DeOrigen { get; set; }
}
