namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un tiempo configurable del sistema (alertas, vencimientos). Lo edita el superadministrador
/// dentro de [Minimo, Maximo]; los códigos están en <see cref="Constants.ParametrosSistemaCodigos"/>.
/// </summary>
public sealed class ParametroSistema
{
    public string Codigo { get; set; } = null!;
    public int Valor { get; set; }

    /// <summary>"minutos" u "horas", tal como se muestra al usuario.</summary>
    public string Unidad { get; set; } = null!;

    public int Minimo { get; set; }
    public int Maximo { get; set; }
    public string Descripcion { get; set; } = null!;
    public DateTime? FechaModificacion { get; set; }
    public Guid? UsuarioModificacionId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
