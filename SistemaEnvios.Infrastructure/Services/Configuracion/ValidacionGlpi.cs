using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// El interruptor de la validación de tickets con GLPI (ParametrosSistema.GLPI_VALIDACION_ACTIVA).
/// Se lee de la base en cada uso, así que cambiarlo aplica sin reiniciar la API.
/// </summary>
internal static class ValidacionGlpi
{
    /// <summary>Sin la fila (script sin ejecutar) se considera encendida: validar es lo seguro.</summary>
    public static async Task<bool> EstaActivaAsync(SistemaEnviosDbContext db, CancellationToken ct)
    {
        var valor = await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva)
            .Select(x => (int?)x.Valor)
            .FirstOrDefaultAsync(ct);
        return valor != 0;
    }

    public static string Texto(int valor) => valor == 0 ? "Apagada" : "Encendida";
}
