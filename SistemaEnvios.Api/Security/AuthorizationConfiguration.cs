using Microsoft.AspNetCore.Authorization;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Api.Security;

public static class AuthorizationConfiguration
{
    private static readonly string[] Permissions =
    [
        PermissionNames.EnviosConsultar,
        PermissionNames.EnviosCrear,
        PermissionNames.EnviosEditar,
        PermissionNames.EnviosDespachar,
        PermissionNames.TransportesGestionar,
        PermissionNames.TransportesConfirmar,
        PermissionNames.TransportesAdministrar,
        PermissionNames.TransportesChofer,
        PermissionNames.ParametrosAdministrar,
        PermissionNames.TramiteTraslado,
        PermissionNames.RecepcionesGestionar,
        PermissionNames.IncidenciasGestionar,
        PermissionNames.EquiposGestionar,
        PermissionNames.CatalogosAdministrar
    ];

    public static IServiceCollection AddApplicationAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            foreach (var permission in Permissions)
            {
                options.AddPolicy(permission, policy =>
                    policy.RequireAssertion(context => HasPermission(context.User, permission)));
            }

            // Basta cualquiera de los permisos de la lista (PoliticasCompuestas).
            foreach (var (politica, permisos) in PoliticasCompuestas.Permisos)
            {
                options.AddPolicy(politica, policy =>
                    policy.RequireAssertion(context => permisos.Any(p => HasPermission(context.User, p))));
            }
        });

        return services;
    }

    private static bool HasPermission(System.Security.Claims.ClaimsPrincipal user, string permission) =>
        user.FindAll("permissions")
            .SelectMany(x => x.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Contains(permission, StringComparer.OrdinalIgnoreCase);
}
