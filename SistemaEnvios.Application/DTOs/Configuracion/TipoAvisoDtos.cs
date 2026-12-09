namespace SistemaEnvios.Application.DTOs.Configuracion;

/// <summary>Una fila de la tabla de avisos (sección Notificaciones de Configuración).</summary>
/// <param name="Areas">Las cuatro columnas de área, siempre (Tecnología, Transportación, Trámite, Filial). Global no es columna.</param>
public sealed record TipoAvisoResponse(
    string Codigo, string Nombre, string Descripcion, bool Activo, bool Suena, bool Bloqueado, bool AdmiteFilial,
    IReadOnlyList<AreaAvisoResponse> Areas);

/// <param name="Rol">TECNOLOGIA, TRANSPORTACION, TRAMITE o FILIAL.</param>
/// <param name="DeOrigen">El código ya emite el aviso a esta área. En un aviso bloqueado no se puede quitar.</param>
public sealed record AreaAvisoResponse(string Rol, bool Activo, bool DeOrigen);

/// <summary>Cambiar un aviso: si se crea, si suena y las áreas que lo reciben.</summary>
public sealed class GuardarTipoAvisoRequest
{
    public bool Activo { get; init; }
    public bool Suena { get; init; }
    /// <summary>Las áreas encendidas (TECNOLOGIA, TRANSPORTACION, TRAMITE, FILIAL); las que falten se apagan.</summary>
    public IReadOnlyList<string>? Areas { get; init; }
}
