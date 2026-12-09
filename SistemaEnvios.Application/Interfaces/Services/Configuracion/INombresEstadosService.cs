using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;

namespace SistemaEnvios.Application.Interfaces.Services.Configuracion;

/// <summary>
/// El nombre y la descripción de los estados del envío. Cambiarlos es solo del perfil Global;
/// leerlos (GET /api/estados-envio/nombres), de cualquier usuario con sesión, porque es la única
/// fuente de las etiquetas del frontend.
/// </summary>
public interface INombresEstadosService
{
    /// <summary>Todos los estados (también los retirados), por id. Sin filtro de perfil.</summary>
    Task<IReadOnlyList<NombreEstadoResponse>> ListarAsync(CancellationToken ct = default);

    /// <summary>
    /// Obligatorio, hasta 100 caracteres y sin repetir el de otro estado (sin distinguir
    /// mayúsculas). El historial ya escrito conserva el nombre de antes.
    /// </summary>
    Task<Result> RenombrarAsync(int estadoEnvioId, RenombrarEstadoRequest request, CancellationToken ct = default);
}
