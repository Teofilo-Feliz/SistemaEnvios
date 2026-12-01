using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// El valor vigente de un parámetro de ParametrosSistema, o el de siempre si falta su fila. Para
/// los parámetros que reemplazaron un número fijo del código (límites, tiempos nuevos): un
/// despliegue a medias (código nuevo sin el script de la base) se comporta como antes en vez de
/// fallar. Se lee en cada uso, así que un cambio en Configuración vale sin reiniciar.
/// </summary>
public static class ParametroVigente
{
    public static async Task<int> ValorAsync(SistemaEnviosDbContext db, string codigo, int porOmision, CancellationToken ct) =>
        await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == codigo)
            .Select(x => (int?)x.Valor).FirstOrDefaultAsync(ct) ?? porOmision;
}
