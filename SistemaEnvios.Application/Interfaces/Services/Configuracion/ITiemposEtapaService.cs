using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El tiempo objetivo de cada etapa del envío (Atención y Atrasado, en horas). Cambiarlo es solo
/// del perfil Global; se lee con la lista de estados (GET /api/estados-envio).
/// </summary>
public interface ITiemposEtapaService
{
    /// <summary>
    /// Cada valor vacío o de 1 a <c>MaxHoras</c>; con los dos, Atrasado mayor que Atención. Solo
    /// estados no finales: un envío cerrado no está atrasado en nada.
    /// </summary>
    Task<Result> CambiarAsync(int estadoEnvioId, CambiarTiemposEtapaRequest request, CancellationToken ct = default);
}
