namespace SistemaEnvios.Application.DTOs.Configuracion;

public sealed record ParentescoResponse(int ParentescoId, string Nombre, int Orden, bool Activo);

public sealed class GuardarParentescoRequest
{
    public string Nombre { get; init; } = "";
}
