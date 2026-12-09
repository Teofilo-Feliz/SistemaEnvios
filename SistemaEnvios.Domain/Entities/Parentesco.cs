namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un parentesco que se elige en el transporte privado (Padre, Madre, Tutor…). Lo administra el
/// perfil Global en la sección Parentescos de Configuración.
/// </summary>
/// <remarks>
/// El transporte privado guarda el texto (<see cref="TransportePrivado.Parentesco"/>), no este id:
/// renombrar o desactivar uno no cambia lo que ya quedó registrado en los envíos viejos.
/// </remarks>
public sealed class Parentesco : AuditoriaEntitie
{
    public int ParentescoId { get; set; }

    /// <summary>Único. Mismo largo que <see cref="TransportePrivado.Parentesco"/>.</summary>
    public string Nombre { get; set; } = null!;

    /// <summary>Posición en la lista de la pantalla; los nuevos van al final.</summary>
    public int Orden { get; set; }

    public bool Activo { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
