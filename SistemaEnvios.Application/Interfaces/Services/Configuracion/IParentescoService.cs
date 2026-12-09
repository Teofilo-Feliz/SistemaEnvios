using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El catálogo de parentescos del transporte privado. Los activos los lee cualquier usuario (la
/// pantalla del envío los ofrece); la lista completa, crear, renombrar y activar/desactivar es
/// solo del perfil Global.
/// </summary>
public interface IParentescoService
{
    /// <summary>Los activos, en su orden. Para cualquier usuario autenticado.</summary>
    Task<Result<IReadOnlyList<ParentescoResponse>>> ListarActivosAsync(CancellationToken ct = default);

    /// <summary>Todos, activos e inactivos, en su orden. Solo Global.</summary>
    Task<Result<IReadOnlyList<ParentescoResponse>>> ListarAsync(CancellationToken ct = default);

    Task<Result<int>> CrearAsync(GuardarParentescoRequest request, CancellationToken ct = default);

    Task<Result> RenombrarAsync(int parentescoId, GuardarParentescoRequest request, CancellationToken ct = default);

    Task<Result> CambiarActivoAsync(int parentescoId, bool activo, CancellationToken ct = default);
}
