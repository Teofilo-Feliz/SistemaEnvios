namespace SistemaEnvios.Domain.Constants;

/// <summary>
/// Autor de lo que hace el sistema por su cuenta (vencer un QR, migrar datos). El historial
/// exige un usuario, y uno fijo y reconocible es más honesto que atribuirlo a una persona.
/// </summary>
public static class UsuarioSistema
{
    public static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-00000000c0de");
}
