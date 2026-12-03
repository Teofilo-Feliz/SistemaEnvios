namespace SistemaEnvios.Domain.Entities;

public sealed class UsuarioReferencia
{
    public Guid UsuarioExternoId { get; set; }
    public string NombreCompleto { get; set; } = null!;
    public string? NumeroEmpleado { get; set; }
    public string? Correo { get; set; }

    /// <summary>Cargo que trae el token (claim <c>position</c>). Solo se guarda y se muestra; no decide nada.</summary>
    public string? Posicion { get; set; }
    public bool EsTecnico { get; set; }

    /// <summary>
    /// Entró al sistema con el rol de chofer. Así aparece en la lista para vincularlo a un
    /// ChoferInterno sin tener que copiar su identificador a mano.
    /// </summary>
    public bool EsChofer { get; set; }
    public bool Activo { get; set; }
    public DateTime FechaUltimaSincronizacion { get; set; }
    public string Origen { get; set; } = "AUTHMANAGER";
    public byte[] RowVersion { get; set; } = [];
    public ICollection<Recepcion> RecepcionesAsignadas { get; set; } = [];
}
