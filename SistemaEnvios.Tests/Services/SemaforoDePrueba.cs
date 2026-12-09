using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Envios;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// El semáforo por etapa con su propia caché y, por omisión, tiempo de reloj y la hora real: cada
/// prueba lee los tiempos de su base sin heredar los de otra.
/// </summary>
internal static class SemaforoDePrueba
{
    public static SemaforoEtapaService Crear(SistemaEnviosDbContext db, CalendarioLaboral? calendario = null, TimeProvider? reloj = null) =>
        new(db, new CalendarioDePrueba(calendario ?? CalendarioDePrueba.DeReloj), new MemoryCache(new MemoryCacheOptions()),
            reloj ?? TimeProvider.System);
}
