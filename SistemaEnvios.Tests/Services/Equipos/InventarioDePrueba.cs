using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Equipos;

/// <summary>
/// El servicio de inventario con sus dependencias reales sobre el mismo contexto, como en
/// producción (todo scoped): Asignar crea el envío con el EnvioService real.
/// </summary>
internal static class InventarioDePrueba
{
    public static InventarioEquipoService Crear(
        SistemaEnviosDbContext db, IUserContext usuario, IValidadorTicketGlpi? validador = null)
    {
        var alcance = AlcanceDePrueba.Crear(db, usuario);
        var casos = new CasoEquipoService(db, new UnitOfWork(db), usuario, alcance);
        var envios = new EnvioService(
            new GenericRepository<Envio>(db), db, new UnitOfWork(db),
            new CrearEnvioRequestValidator(), new ActualizarEnvioRequestValidator(),
            usuario, alcance, casos, validador ?? new ValidadorTicketDePrueba(), SemaforoDePrueba.Crear(db));
        return new InventarioEquipoService(db, new UnitOfWork(db), usuario, alcance, casos, envios);
    }
}
