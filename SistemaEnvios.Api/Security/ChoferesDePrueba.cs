using System.Globalization;
using System.Security.Claims;

namespace SistemaEnvios.Api.Security;

/// <summary>
/// PROVISIONAL, solo para QA y desarrollo: trata como chofer a los usuarios listados en
/// <c>Custodia:ChoferesDePrueba</c>, aunque su token no traiga el rol. Cada entrada es el "sub" o
/// el correo del usuario, o <c>puesto:Nombre del puesto</c> para todos los de ese puesto.
/// </summary>
/// <remarks>
/// Existe porque el rol "Chofer" todavía no está creado en AuthManager y sin él nadie puede probar
/// la pantalla del chofer. Le agrega al usuario el rol, y desde ahí todo sigue el camino normal:
/// PerfilesPorPosicion le da el alcance y PermisosPorPosicion el permiso. No concede nada que la
/// base no tenga mapeado para ese rol.
///
/// La entrada por puesto existe solo aquí, para probar con un usuario que ya existe. En el sistema
/// real el puesto no concede nada (ver 20260911_AccesoSoloPorRoles.sql).
///
/// Program.cs no lo registra en Producción. Cuando el rol exista en AuthManager, se vacía la lista
/// y esta clase se puede borrar.
/// </remarks>
public sealed class ChoferesDePrueba
{
    /// <summary>Nombre del rol de chofer, el mismo que siembra 20261106_RolChofer.sql.</summary>
    public const string Rol = "Chofer";

    private const string PrefijoPuesto = "puesto:";

    private readonly HashSet<string> usuarios;
    private readonly string[] puestos;

    public ChoferesDePrueba(IEnumerable<string> entradas)
    {
        var limpias = entradas.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToArray();
        puestos = limpias
            .Where(x => x.StartsWith(PrefijoPuesto, StringComparison.OrdinalIgnoreCase))
            .Select(x => x[PrefijoPuesto.Length..].Trim())
            .Where(x => x.Length > 0)
            .ToArray();
        usuarios = limpias
            .Where(x => !x.StartsWith(PrefijoPuesto, StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool Aplica(ClaimsPrincipal principal)
    {
        if (usuarios.Contains(principal.FindFirst("sub")?.Value ?? string.Empty)
            || usuarios.Contains(principal.FindFirst("email")?.Value ?? string.Empty))
            return true;

        // AuthManager escribe el puesto unas veces con tilde y otras sin ella.
        var puesto = principal.FindFirst(ClavesDeAcceso.ClaimPosicion)?.Value?.Trim();
        return puesto is { Length: > 0 } && puestos.Any(x => string.Compare(x, puesto, CultureInfo.InvariantCulture,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0);
    }
}
