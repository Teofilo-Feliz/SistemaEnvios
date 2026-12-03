namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>
/// Con quién quedó vinculado el chofer al guardarlo, para que un código mal escrito que coincide
/// con otra persona se note al momento. Sin vínculo, espera su primer inicio de sesión.
/// </summary>
public sealed record ResultadoVinculoChoferResponse(int ChoferInternoId, bool Vinculado, string? NombreUsuario, string? CorreoUsuario);
