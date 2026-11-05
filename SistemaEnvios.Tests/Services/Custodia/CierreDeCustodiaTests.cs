using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cuando el envío llega a destino, el tramo del chofer se cierra: deja de verlo en "Mis envíos",
/// pierde el alcance sobre él y el envío queda libre para otra asignación.
/// </summary>
public sealed class CierreDeCustodiaTests
{
    [Fact]
    public async Task RecepcionEnFilial_CierraLaAsignacionDelChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial, equipos: 1);
        var asignacion = await ConfirmadaAsync(e, envio);
        var servicio = Recepciones(db);
        var recepcionId = (await servicio.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId })).Value;
        await servicio.VerificarEquipoAsync(new VerificarEquipoRequest
        {
            RecepcionId = recepcionId,
            EnvioEquipoId = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).SingleAsync(),
            Estado = EstadoRecepcionEquipoEnum.Verificado,
        });

        var r = await servicio.CompletarAsync(recepcionId);

        Assert.True(r.IsSuccess, r.Error);
        await db.Entry(asignacion).ReloadAsync();
        Assert.False(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, asignacion.Resultado);
    }

    private static async Task<AsignacionChofer> ConfirmadaAsync(EscenarioCustodia e, Envio envio)
    {
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return a;
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(EscenarioCustodia.UsuarioFilial);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }
}
