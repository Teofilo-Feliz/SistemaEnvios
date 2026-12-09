using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// Los avisos uno por uno (sección Notificaciones de Configuración): cuáles se crean, a qué áreas
/// van y cuáles suenan. Solo el perfil Global. Un cambio vale para los avisos que se creen después.
/// </summary>
public interface ITiposAvisoService
{
    Task<Result<IReadOnlyList<TipoAvisoResponse>>> ListarAsync(CancellationToken ct = default);

    Task<Result> GuardarAsync(string codigo, GuardarTipoAvisoRequest request, CancellationToken ct = default);
}
