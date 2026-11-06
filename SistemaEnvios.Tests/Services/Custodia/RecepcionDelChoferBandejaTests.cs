using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// "Recepción del chofer" (Fase 7): sin el flujo anterior, lo que espera es lo entregado al
/// chofer que él todavía no confirmó con el QR. Desde ahí Transportación confirma en su nombre
/// si hace falta (confirmación manual).
/// </summary>
public sealed class RecepcionDelChoferBandejaTests
{
    [Fact]
    public async Task ListaLoEntregadoAlChoferSinConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var esperando = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, esperando, e.Chofer, activa: true);
        await EnCaminoAsync(e);

        var r = await Servicio(db, Transportacion()).ListarPendientesDeCustodiaAsync(new ParametrosPaginaSimple());

        Assert.True(r.IsSuccess, r.Error);
        var fila = Assert.Single(r.Value!.Items);
        Assert.Equal(esperando.EnvioId, fila.EnvioId);
        Assert.Equal("Ramón Castillo", fila.NombreChofer);
        Assert.Equal(1, r.Value.TotalItems);
    }

    // En un cambio de chofer el transporte todavía dice el anterior: manda la asignación.
    [Fact]
    public async Task MuestraElChoferDeLaAsignacion_NoElDelTransporte()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.OtroChofer, activa: true);

        var r = await Servicio(db, Transportacion()).ListarPendientesDeCustodiaAsync(new ParametrosPaginaSimple());

        Assert.Equal("José Encarnación", Assert.Single(r.Value!.Items).NombreChofer);
    }

    // El flujo anterior se retiró: un envío que quedara en ENTREGADO_TRANSPORTACION no es de aquí
    // (lo migra el script de la Fase 7 o se revisa a mano).
    [Fact]
    public async Task NoListaElFlujoAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var viejo = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATransportacion);
        var t = db.TransportesInternos.Single(x => x.Transporte.EnvioId == viejo.EnvioId);
        t.FechaEntregaTransportacion = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var r = await Servicio(db, Transportacion()).ListarPendientesDeCustodiaAsync(new ParametrosPaginaSimple());

        Assert.Empty(r.Value!.Items);
    }

    [Fact]
    public async Task LaFilialSoloVeLoSuyo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        IUserContext otraFilial = FakeUserContext.ConRoles(Guid.NewGuid(), "Administrador de Filial", 99, "Administrador de Filial");

        var r = await Servicio(db, otraFilial).ListarPendientesDeCustodiaAsync(new ParametrosPaginaSimple());

        Assert.Empty(r.Value!.Items);
    }

    private static TransporteService Servicio(SistemaEnviosDbContext db, IUserContext u) =>
        new(db, new UnitOfWork(db), new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
            u, AlcanceDePrueba.Crear(db, u));
}
