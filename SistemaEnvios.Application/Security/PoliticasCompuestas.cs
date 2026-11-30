namespace SistemaEnvios.Application.Security;

/// <summary>
/// Políticas que se cumplen con cualquiera de varios permisos. Existen para no conceder un
/// permiso amplio solo por una pantalla compartida: Trámite y Archivo tiene únicamente
/// <see cref="PermissionNames.TramiteTraslado"/> y aun así necesita leer sus avisos.
/// </summary>
/// <remarks>
/// Cada política se registra en AuthorizationConfiguration con su lista de permisos en
/// <see cref="Permisos"/>. No son permisos: nadie las concede en AuthManager.
/// </remarks>
public static class PoliticasCompuestas
{
    /// <summary>
    /// La campana: los avisos que le tocan al perfil del usuario. Qué avisos son lo decide
    /// NotificacionService.ListarMiasAsync por el perfil, no esta política.
    /// </summary>
    public const string NotificacionesPropias = "notificaciones.propias";

    /// <summary>
    /// Consultar la bandeja y el historial de Trámite y Archivo (api/tramite, solo GET): Trámite
    /// opera, Global supervisa. Quién ve qué lo decide TramiteService por el perfil; los demás
    /// perfiles con envios.consultar reciben 403 desde el servicio. Operar sigue exigiendo
    /// <see cref="PermissionNames.TramiteTraslado"/>.
    /// </summary>
    public const string TramiteConsulta = "tramite.consulta";

    /// <summary>Los permisos que satisfacen cada política (basta uno).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Permisos =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [NotificacionesPropias] = [PermissionNames.EnviosConsultar, PermissionNames.TramiteTraslado],
            [TramiteConsulta] = [PermissionNames.TramiteTraslado, PermissionNames.EnviosConsultar]
        };
}
