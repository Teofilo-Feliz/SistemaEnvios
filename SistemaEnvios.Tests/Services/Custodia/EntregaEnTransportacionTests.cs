using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// El chofer llega a la sede y entrega en Transportación, de un toque, todo lo que trae hacia
/// Tecnología. Todo o nada: si uno no se puede entregar, no se entrega ninguno.
/// </summary>
public sealed class EntregaEnTransportacionTests
{
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);

    [Fact]
    public async Task Lote_TresEnvios_QuedanRecibidosPorTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await EnCaminoAsync(e), await EnCaminoAsync(e), await EnCaminoAsync(e) };

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(envios), Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(3, r.Value!.Entregados);
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Lote_CierraLasAsignacionesYRegistraLaEntrega()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);

        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.False(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, asignacion.Resultado);
        Assert.NotNull(asignacion.FechaEntregaDestino);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino);
        Assert.Equal(18.4861m, evento.Latitud);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, evento.UsuarioId);
    }

    [Fact]
    public async Task Lote_UnaNotificacionATramitePorEnvio()
    {
        // Quien recoge en Transportación y lleva a Tecnología es Trámite y Archivo: el aviso es suyo.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await EnCaminoAsync(e), await EnCaminoAsync(e) };

        await Servicio(db).EntregarEnTransportacionAsync(Lote(envios), Flota);

        var avisos = await db.Notificaciones.ToListAsync();
        Assert.Equal(2, avisos.Count);
        Assert.All(avisos, x => Assert.Equal("TRAMITE", x.DestinatarioRol));
        Assert.All(avisos, x => Assert.Equal("ENVIO_DISPONIBLE_TRAMITE", x.Tipo));
    }

    [Fact]
    public async Task Lote_IdsRepetidos_SeEntregaUnaVez()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Servicio(db).EntregarEnTransportacionAsync(
            new EntregaLoteRequest { EnvioIds = [envio.EnvioId, envio.EnvioId] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(1, r.Value!.Entregados);
        Assert.Single(await db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task Lote_EnvioDeOtroChofer_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var mio = await EnCaminoAsync(e);
        var ajeno = await EnCaminoAsync(e, e.OtroChofer);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(mio, ajeno), Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        // A otro chofer no se le revela el número de un envío ajeno: solo el identificador que mandó.
        Assert.Contains($"#{ajeno.EnvioId}", r.Error);
        Assert.DoesNotContain(ajeno.NumeroEnvio, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(mio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Lote_EnvioHaciaFilial_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ida = await EnCaminoAsync(e);
        var vuelta = await EnCaminoAsync(e, direccion: DireccionEnvioEnum.HaciaFilial);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(ida, vuelta), Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains(vuelta.NumeroEnvio, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(ida)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Lote_EnvioYaEntregado_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Servicio(db).EntregarEnTransportacionAsync(Lote(envio), Flota);
        var otro = await EnCaminoAsync(e);

        var r = await Servicio(db).EntregarEnTransportacionAsync(Lote(envio, otro), Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(otro)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Lote_Vacio_ErrorDeValidacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).EntregarEnTransportacionAsync(new EntregaLoteRequest(), Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Selecciona al menos un envío.", r.Error);
    }

    /// <summary>Un envío hacia Tecnología en tránsito, ya confirmado por el chofer.</summary>
    private static async Task<Envio> EnCaminoAsync(
        EscenarioCustodia e, ChoferInterno? chofer = null, DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaTecnologia)
    {
        chofer ??= e.Chofer;
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, direccion, chofer: chofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static EntregaLoteRequest Lote(params Envio[] envios) => new() { EnvioIds = [.. envios.Select(x => x.EnvioId)] };

    private static ChoferService Servicio(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
