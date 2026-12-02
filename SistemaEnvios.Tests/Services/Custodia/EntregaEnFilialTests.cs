using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Vuelta: el chofer deja el envío en la filial y la filial verifica los equipos. Hasta que la
/// filial reciba, el chofer sigue respondiendo (visto en QA con ENV-2026-11-001023, que no tenía
/// cómo marcarse como entregado).
/// </summary>
public sealed class EntregaEnFilialTests
{
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4539m, -70.7369m);

    [Fact]
    public async Task EntregaFilial_QuedaPendienteDeRecepcion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task EntregaFilial_ElChoferSigueRespondiendoHastaQueLaFilialReciba()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.True(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, asignacion.Resultado);
        Assert.NotNull(asignacion.FechaEntregaDestino);
        // Sigue en su lista, marcado como entregado en la filial.
        var lista = (await Chofer(db).ListarMisEnviosAsync()).Value!;
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionFilial, lista.Grupos.Single().Envios.Single().EstadoCodigo);
    }

    [Fact]
    public async Task EntregaFilial_RegistraEventoConUbicacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId], Latitud = 18.45m, Longitud = -70.73m }, Flota);

        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino);
        Assert.Equal(18.45m, evento.Latitud);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, evento.UsuarioId);
    }

    [Fact]
    public async Task EntregaFilial_EnvioHaciaTecnologia_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e, DireccionEnvioEnum.HaciaTecnologia);

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede entregarse en la filial: va hacia la sede, no hacia una filial.", r.Error);
    }

    [Fact]
    public async Task EntregaFilial_DosVeces_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task EntregaFilial_DeOtroChofer_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e, chofer: e.OtroChofer);

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task RecepcionFilial_DesdePendiente_CierraLaAsignacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        var r = await RecibirTodoAsync(db, envio);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.RecibidoEnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.False(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, asignacion.Resultado);
        // El chofer ya marcó la entrega: la recepción no registra otra.
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino).ToListAsync());
    }

    /// <summary>Si el chofer olvidó marcar la entrega, la filial igual recibe, y queda dicho quién la registró.</summary>
    [Fact]
    public async Task RecepcionFilial_DesdeEnTransito_RegistraQueLaEntregaLaAnotoLaFilial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        var r = await RecibirTodoAsync(db, envio);

        Assert.True(r.IsSuccess, r.Error);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaEnDestino);
        Assert.Equal("Registrada por la filial al recibir.", evento.Observaciones);
        Assert.False((await db.AsignacionesChofer.SingleAsync()).Activa);
    }

    private static async Task<Envio> EnCaminoAFilialAsync(
        EscenarioCustodia e, DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaFilial, ChoferInterno? chofer = null)
    {
        chofer ??= e.Chofer;
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, direccion, equipos: 1, chofer: chofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    /// <summary>La filial lo recibe en «Recibir envíos»: con su código si el chofer marcó la entrega; si no, con motivo.</summary>
    private static async Task<Result> RecibirTodoAsync(SistemaEnviosDbContext db, Envio envio)
    {
        var conCodigo = await db.AsignacionesChofer.AnyAsync(x => x.EnvioId == envio.EnvioId && x.Activa && x.TokenEntregaSede != null);
        var r = conCodigo
            ? await RecepcionFilialDePrueba.RecibirConCodigoAsync(db, envio.EnvioId)
            : await RecepcionFilialDePrueba.RecibirSinQrAsync(db, envio.EnvioId);
        return r.IsSuccess ? Result.Success() : Result.Failure(r.Error!, r.ErrorType);
    }

    private static ChoferService Chofer(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
