using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Api.Security;

/// <summary>
/// AuthManager emite la posición del usuario ("Asistente Administrativo") y permisos de otras
/// aplicaciones ("evaluador"), no los permisos de este sistema. Esta transformación deriva los
/// permisos propios desde PermisosPorPosicion y los inyecta como claims "permissions", que es
/// de donde AuthorizationConfiguration los lee. Corre después de autenticar y antes de
/// autorizar, así que las políticas [Authorize] y IUserContext ven lo mismo.
/// </summary>
public sealed class PermisosPorPosicionTransformation(
    SistemaEnviosDbContext db,
    IMemoryCache cache,
    ILogger<PermisosPorPosicionTransformation> registro) : IClaimsTransformation
{
    private const string ClaimPermisos = "permissions";
    private const string ClaimPosicion = "position";
    private const string MarcaAplicada = "sistema_envios_permisos_resueltos";
    private static readonly TimeSpan VigenciaCache = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> PermisosConocidos = typeof(PermissionNames)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(x => x.IsLiteral && x.FieldType == typeof(string))
        .Select(x => (string)x.GetRawConstantValue()!)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Todo menos 'transportes.chofer': ese no abre una pantalla sino que identifica a la persona
    /// como chofer, y al cargar el perfil la registraría en la flota. Global ya consulta la
    /// pantalla de cualquier chofer sin serlo.
    /// </summary>
    private static readonly string[] PermisosDeGlobal = [.. PermisosConocidos
        .Where(x => !string.Equals(x, PermissionNames.TransportesChofer, StringComparison.OrdinalIgnoreCase))];

    private const byte PerfilGlobal = (byte)PerfilAlcance.Global;

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.HasClaim(MarcaAplicada, "1")) return principal;
        if (principal.Identity is not ClaimsIdentity identidad || !identidad.IsAuthenticated) return principal;

        var permisos = principal.FindAll(ClaimPermisos)
            .SelectMany(x => x.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(PermisosConocidos.Contains)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var roles = ClavesDeAcceso.Roles(principal);
        foreach (var rol in roles)
            permisos.UnionWith(await PermisosDePosicionAsync(rol));

        // El perfil Global es el superadministrador del sistema: tiene todos los permisos, aunque
        // a su rol le falte alguna fila en PermisosPorPosicion. Así un permiso nuevo no lo deja
        // fuera de una pantalla hasta que alguien siembre la fila.
        if (permisos.Contains(PermissionNames.AlcanceGlobal) || await EsGlobalAsync(roles))
            permisos.UnionWith(PermisosDeGlobal);

        if (permisos.Count == 0)
        {
            var claves = ClavesDeAcceso.Describir(principal);
            if (cache.TryGetValue($"aviso-claves::{claves}", out _) == false)
            {
                cache.Set($"aviso-claves::{claves}", true, TimeSpan.FromHours(1));
                registro.LogWarning(
                    "Usuario autenticado sin permisos en este sistema: {Claves}. Agregue esa clave a PerfilesPorPosicion y PermisosPorPosicion; hasta entonces todas las pantallas responderán 403.",
                    claves);
            }
        }

        var resultado = principal.Clone();
        var destino = (ClaimsIdentity)resultado.Identity!;
        foreach (var claim in destino.FindAll(ClaimPermisos).ToArray())
            destino.RemoveClaim(claim);
        foreach (var permiso in permisos)
            destino.AddClaim(new Claim(ClaimPermisos, permiso));
        destino.AddClaim(new Claim(MarcaAplicada, "1"));
        return resultado;
    }

    /// <summary>Si alguno de los roles está mapeado al perfil Global en PerfilesPorPosicion.</summary>
    private async Task<bool> EsGlobalAsync(IReadOnlyList<string> roles)
    {
        if (roles.Count == 0) return false;
        var clave = $"rol-global::{string.Join('|', roles.Select(x => x.ToUpperInvariant()).Order())}";
        if (cache.TryGetValue(clave, out bool cacheado)) return cacheado;

        var esGlobal = await db.PerfilesPorPosicion.AsNoTracking()
            .AnyAsync(x => roles.Contains(x.Posicion) && x.Perfil == PerfilGlobal);

        cache.Set(clave, esGlobal, VigenciaCache);
        return esGlobal;
    }

    private async Task<IReadOnlyCollection<string>> PermisosDePosicionAsync(string posicion)
    {
        var clave = $"permisos-posicion::{posicion.ToUpperInvariant()}";
        if (cache.TryGetValue(clave, out IReadOnlyCollection<string>? cacheado) && cacheado is not null)
            return cacheado;

        var permisos = await db.PermisosPorPosicion.AsNoTracking()
            .Where(x => x.Posicion == posicion)
            .Select(x => x.Permiso)
            .ToArrayAsync();

        cache.Set(clave, (IReadOnlyCollection<string>)permisos, VigenciaCache);
        return permisos;
    }
}