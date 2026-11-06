using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Security;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// El módulo de Configuración es del perfil Global. El perfil sale de los roles del token, como en
/// el resto del sistema; no hay un permiso propio. Se verifica en el servicio, no en el menú.
/// </summary>
internal static class SoloGlobal
{
    public const string Mensaje = "Solo el perfil Global puede cambiar la configuración del sistema.";

    public static async Task<Result> VerificarAsync(IAlcanceEnvios alcance, CancellationToken ct) =>
        await alcance.ResolverPerfilAsync(ct) == PerfilAlcance.Global
            ? Result.Success()
            : Result.Failure(Mensaje, ErrorType.Forbidden);
}
