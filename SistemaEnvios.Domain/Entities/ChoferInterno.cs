namespace SistemaEnvios.Domain.Entities;

public sealed class ChoferInterno : AuditoriaEntitie
{
    public int ChoferInternoId { get; set; }
    public string NombreCompleto { get; set; } = null!;
    public string NumeroEmpleado { get; set; } = null!;
    public bool Activo { get; set; }

    /// <summary>
    /// Usuario de AuthManager del chofer. Lo vincula el administrador de la flota; sin él, el
    /// chofer no puede confirmar desde su flota y solo queda la confirmación manual.
    /// </summary>
    public Guid? UsuarioId { get; set; }
    public ICollection<TransporteInterno> Transportes { get; set; } = [];
    public byte[] RowVersion { get; set; } = [];
}
