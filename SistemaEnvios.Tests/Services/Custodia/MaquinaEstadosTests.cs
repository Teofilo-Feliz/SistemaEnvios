using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Custodia;

public sealed class MaquinaEstadosTests
{
    private static readonly Guid Usuario = EscenarioCustodia.UsuarioFilial;

    [Fact]
    public async Task Aplicar_ConTransicionActiva_CambiaEstadoYEscribeHistorial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EnFilial));

        var r = await new MaquinaEstados(db).AplicarAsync(envio, EstadoEnvioCodigos.EntregadoAChofer, Usuario, DateTime.UtcNow, "Entregado al chofer.", default);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId, envio.EstadoEnvioId);
        var historial = Assert.Single(db.HistorialEstadosEnvio.Local);
        Assert.Equal("Entregado al chofer.", historial.Observaciones);
        Assert.Equal(envio.UbicacionOrigenId, historial.UbicacionId);
    }

    [Fact]
    public async Task Aplicar_SinTransicion_FallaConConflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EnFilial));

        var r = await new MaquinaEstados(db).AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorChofer, Usuario, DateTime.UtcNow, "x", default);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, envio.EstadoEnvioId);
        Assert.Empty(db.HistorialEstadosEnvio.Local);
    }

    [Fact]
    public async Task Aplicar_DosVecesSeguidas_EncadenaRecibidoYTransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer));
        var maquina = new MaquinaEstados(db);
        var fecha = DateTime.UtcNow;

        Assert.True((await maquina.AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorChofer, Usuario, fecha, "a", default)).IsSuccess);
        Assert.True((await maquina.AplicarAsync(envio, EstadoEnvioCodigos.EnTransito, Usuario, fecha, "b", default)).IsSuccess);

        Assert.Equal(EstadoEnvioCodigos.EnTransito, envio.EstadoEnvio.Codigo);
        Assert.Equal(2, db.HistorialEstadosEnvio.Local.Count);
    }

    [Fact]
    public async Task Aplicar_EstadoDeLlegada_RegistraLaUbicacionDestino()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, Domain.Enums.DireccionEnvioEnum.HaciaFilial));

        await new MaquinaEstados(db).AplicarAsync(envio, EstadoEnvioCodigos.PendienteRecepcionFilial, Usuario, DateTime.UtcNow, "x", default);

        Assert.Equal(envio.UbicacionDestinoId, Assert.Single(db.HistorialEstadosEnvio.Local).UbicacionId);
    }

    [Fact]
    public async Task Registro_AgregaEventoSinGuardar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        new RegistroCustodia(db).Registrar(envio.EnvioId, TiposEventoCustodia.Escaneo, Usuario, DateTime.UtcNow,
            choferId: e.Chofer.ChoferInternoId, dispositivo: new DatosDispositivo("10.0.0.1", "Android", 19.2m, -70.5m));

        var evento = Assert.Single(db.EventosCustodia.Local);
        Assert.Equal("10.0.0.1", evento.Ip);
        Assert.Equal(19.2m, evento.Latitud);
        Assert.Equal(0, await db.EventosCustodia.CountAsync());
    }
}
