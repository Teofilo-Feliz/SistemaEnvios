using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// El chofer ve solo los envíos que tiene asignados, sin importar la filial: su alcance es la
/// asignación activa a su nombre, no una ubicación.
/// </summary>
public sealed class AlcancePerfilChoferTests
{
    [Fact]
    public async Task Chofer_VeSoloEnviosConAsignacionActivaSuya()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var suyoActivo = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var suyoInactivo = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var ajeno = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer, chofer: e.OtroChofer);
        await AsignarAsync(e, suyoActivo, e.Chofer, activa: true);
        await AsignarAsync(e, suyoInactivo, e.Chofer, activa: false);
        await AsignarAsync(e, ajeno, e.OtroChofer, activa: true);

        var ids = await (await Alcance(db, EscenarioCustodia.UsuarioChofer).FiltrarAsync(db.Envios))
            .Select(x => x.EnvioId).ToListAsync();

        Assert.Equal([suyoActivo.EnvioId], ids);
    }

    [Fact]
    public async Task Chofer_NoVerificaEnvioDeOtroChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ajeno = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer, chofer: e.OtroChofer);
        await AsignarAsync(e, ajeno, e.OtroChofer, activa: true);

        var r = await Alcance(db, EscenarioCustodia.UsuarioChofer).VerificarAsync(ajeno.EnvioId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("El envío no está asignado a usted.", r.Error);
    }

    [Fact]
    public async Task Chofer_VerificaSuEnvio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var suyo = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AsignarAsync(e, suyo, e.Chofer, activa: true);

        Assert.True((await Alcance(db, EscenarioCustodia.UsuarioChofer).VerificarAsync(suyo.EnvioId)).IsSuccess);
    }

    [Fact]
    public async Task Chofer_NoVeEquiposDeInventario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var equipos = await (await Alcance(db, EscenarioCustodia.UsuarioChofer).FiltrarEquiposAsync(db.Equipos)).ToListAsync();

        Assert.Empty(equipos);
    }

    [Fact]
    public async Task Chofer_NoOperaSobreUbicaciones()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Alcance(db, EscenarioCustodia.UsuarioChofer).VerificarUbicacionAsync(e.Filial.UbicacionId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task UsuarioChoferSinVincular_NoVeNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AsignarAsync(e, envio, e.Chofer, activa: true);

        var ids = await (await Alcance(db, Guid.NewGuid()).FiltrarAsync(db.Envios)).ToListAsync();

        Assert.Empty(ids);
    }

    private static IAlcanceEnvios Alcance(SistemaEnviosDbContext db, Guid usuario) =>
        AlcanceDePrueba.Crear(db, FakeUserContext.ConRoles(usuario, "Chofer de Transportación", EscenarioCustodia.FilialExternaId, "Chofer"));

    internal static async Task<AsignacionChofer> AsignarAsync(EscenarioCustodia e, Envio envio, ChoferInterno chofer, bool activa)
    {
        var transporte = await e.Db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var asignacion = new AsignacionChofer
        {
            EnvioId = envio.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = chofer.ChoferInternoId,
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId,
            EntregadoPorUsuarioId = EscenarioCustodia.UsuarioFilial, TokenQr = Guid.NewGuid(),
            FechaEntrega = DateTime.UtcNow,
            Resultado = activa ? ResultadoAsignacionChoferEnum.Pendiente : ResultadoAsignacionChoferEnum.Rechazada,
            Activa = activa
        };
        e.Db.AsignacionesChofer.Add(asignacion);
        await e.Db.SaveChangesAsync();
        return asignacion;
    }
}
