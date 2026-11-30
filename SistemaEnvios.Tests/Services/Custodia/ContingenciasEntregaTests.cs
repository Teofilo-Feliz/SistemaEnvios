using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cuando el chofer no confirma desde su teléfono: quien entregó declara que se lo llevó (solo si
/// hay constancia de que escaneó), o Transportación confirma en su nombre. En los dos casos queda
/// el motivo, y el chofer ve un aviso para reconocer lo que se declaró por él.
/// </summary>
public sealed class ContingenciasEntregaTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000c1");
    private static readonly DatosDispositivo Telefono = new("10.0.0.9", "Android", null, null);

    [Fact]
    public async Task RetiroDeclarado_ConEscaneo_QuedaEnTransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se fue con prisa sin confirmar." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var a = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal((ResultadoAsignacionChoferEnum.Confirmada, TipoConfirmacionChoferEnum.Declarada, "Se fue con prisa sin confirmar.", true),
            (a.Resultado, a.TipoConfirmacion, a.Motivo, a.Activa));
        Assert.NotNull(a.FechaConfirmacion);
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RetiroDeclarado));
        Assert.True((await db.TransportesInternos.SingleAsync()).EntregaConfirmada);
    }

    [Fact]
    public async Task RetiroDeclarado_SinEscaneo_ConflictoConMensajeExacto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, _) = await EntregadoAsync(e);

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("No hay registro de que el chofer escaneara el QR; escala el caso a Transportación.", r.Error);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RetiroDeclarado_SinMotivo_Validacion(string motivo)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = motivo });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task RetiroDeclarado_MotivoDemasiadoLargo_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = new string('x', 2001) });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task RetiroDeclarado_Ida_QuienNoEntregoNoDeclara()
    {
        // En la ida entregó la filial: Global no estuvo ahí y no puede dar fe. Para eso está la
        // confirmación manual, que deja la atribución correcta.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);

        var r = await Entregas(db, FakeUserContext.Global(UsuarioTransportacion))
            .DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Fact]
    public async Task RetiroDeclarado_Vuelta_TransportacionDeclara()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);
        var entrega = await Entregas(db, Transportacion()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        await Chofer(db).AbrirEntregaAsync(entrega.Value!.TokenQr, Telefono);

        var r = await Entregas(db, Transportacion()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task RetiroDeclarado_ChoferInactivo_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);
        e.Chofer.Activo = false;
        await db.SaveChangesAsync();

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Estado_TrasVencerUnCambioEnRuta_MuestraAlChoferQueLoTiene()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.IncidenciaEnTransportacion);
        var transporte = await db.Transportes.SingleAsync();
        AsignacionChofer Fila(ChoferInterno c, ResultadoAsignacionChoferEnum r, bool activa) => new()
        {
            EnvioId = envio.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = c.ChoferInternoId,
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, EntregadoPorUsuarioId = UsuarioTransportacion,
            TokenQr = Guid.NewGuid(), FechaEntrega = DateTime.UtcNow, Resultado = r, Activa = activa
        };
        db.AsignacionesChofer.Add(Fila(e.Chofer, ResultadoAsignacionChoferEnum.Confirmada, activa: true));
        await db.SaveChangesAsync();
        db.AsignacionesChofer.Add(Fila(e.OtroChofer, ResultadoAsignacionChoferEnum.Vencida, activa: false));
        await db.SaveChangesAsync();

        var r = await Entregas(db, Transportacion()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(e.Chofer.ChoferInternoId, r.Value!.ChoferInternoId);
    }

    [Fact]
    public async Task RetiroDeclarado_Vuelta_LaFilialNoDeclara()
    {
        // En la vuelta entregó Transportación: la filial no puede declarar por ella.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);
        var entrega = await Entregas(db, Transportacion()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        await Chofer(db).AbrirEntregaAsync(entrega.Value!.TokenQr, Telefono);

        var r = await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task RetiroDeclarado_ChoferVeAvisoParaConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);
        await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        var mis = await Chofer(db).ListarMisEnviosAsync();

        Assert.True(mis.IsSuccess, mis.Error);
        Assert.Equal([envio.EnvioId], mis.Value!.CustodiaDeclaradaPorReconocer);
    }

    [Fact]
    public async Task Reconocer_QuitaElAviso()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);
        await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        var r = await Chofer(db).ReconocerRetiroDeclaradoAsync(envio.EnvioId, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty((await Chofer(db).ListarMisEnviosAsync()).Value!.CustodiaDeclaradaPorReconocer);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.Confirmacion);
        Assert.Equal("El chofer reconoce la custodia declarada por quien entregó.", evento.Observaciones);
        // Reconocer dos veces no deja dos constancias.
        Assert.True((await Chofer(db).ReconocerRetiroDeclaradoAsync(envio.EnvioId, Telefono)).IsSuccess);
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.Confirmacion));
    }

    [Fact]
    public async Task Reconocer_OtroChofer_NoPuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);
        await Entregas(db, Filial()).DeclararRetiroAsync(envio.EnvioId, new MotivoRequest { Motivo = "Se lo llevó." });

        var r = await Chofer(db, EscenarioCustodia.UsuarioOtroChofer).ReconocerRetiroDeclaradoAsync(envio.EnvioId, Telefono);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Empty(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.Confirmacion));
    }

    [Fact]
    public async Task ConfirmacionManual_Transportacion_QuedaEnTransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, _) = await EntregadoAsync(e);

        var r = await Entregas(db, Transportacion()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "Teléfono sin batería; confirmó por radio." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var a = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal((ResultadoAsignacionChoferEnum.Confirmada, TipoConfirmacionChoferEnum.Manual),
            (a.Resultado, a.TipoConfirmacion));
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.ConfirmacionManual));
    }

    [Fact]
    public async Task ConfirmacionManual_ChoferSinUsuario_EsLaSalida()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        e.Chofer.UsuarioId = null;
        await db.SaveChangesAsync();
        var (envio, _) = await EntregadoAsync(e);

        var r = await Entregas(db, Transportacion()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "El chofer no tiene usuario todavía." });

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task ConfirmacionManual_Filial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, _) = await EntregadoAsync(e);

        var r = await Entregas(db, Filial()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "x" });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("Solo Transportación puede confirmar en nombre del chofer.", r.Error);
    }

    [Fact]
    public async Task ConfirmacionManual_YaConfirmada_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, _) = await EntregadoAsync(e);
        await Entregas(db, Transportacion()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "Sin batería." });

        var r = await Entregas(db, Transportacion()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "Otra vez." });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.ConfirmacionManual));
    }

    [Fact]
    public async Task ConfirmacionManual_CambioEnRuta_ElTransportePasaAlNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync()
        }, Telefono);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId,
            new CambiarChoferEnRutaRequest { ChoferInternoId = e.OtroChofer.ChoferInternoId, Tipo = TiposIncidencia.Averia, Motivo = "Se averió el camión." });
        Assert.True(cambio.IsSuccess, cambio.Error);

        var r = await Entregas(db, Transportacion()).ConfirmarManualAsync(envio.EnvioId, new MotivoRequest { Motivo = "Confirmó por teléfono." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(e.OtroChofer.ChoferInternoId, (await db.TransportesInternos.SingleAsync()).ChoferInternoId);
        Assert.Equal(e.OtroChofer.ChoferInternoId, (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).ChoferInternoId);
    }

    [Fact]
    public async Task AlertasAbiertas_FilialVeSoloLasSuyas()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (suyo, _) = await EntregadoAsync(e);
        var otraFilial = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        db.Ubicaciones.Add(otraFilial);
        await db.SaveChangesAsync();
        var (ajeno, _) = await EntregadoAsync(e, FakeUserContext.Global(UsuarioTransportacion));
        ajeno.UbicacionOrigenId = otraFilial.UbicacionId;
        foreach (var a in db.AsignacionesChofer)
        {
            a.FechaPrimerEscaneo = DateTime.UtcNow.AddMinutes(-30);
            a.FechaAlertaEscaneo = DateTime.UtcNow.AddMinutes(-10);
        }
        await db.SaveChangesAsync();

        var filial = await Entregas(db, Filial()).ListarAlertasAbiertasAsync();
        var transportacion = await Entregas(db, Transportacion()).ListarAlertasAbiertasAsync();

        Assert.True(filial.IsSuccess, filial.Error);
        var alerta = Assert.Single(filial.Value!);
        Assert.Equal((suyo.EnvioId, "ESCANEO_SIN_CONFIRMAR", "Ramón Castillo"), (alerta.EnvioId, alerta.Tipo, alerta.NombreChofer));
        Assert.Equal(2, transportacion.Value!.Count);
    }

    [Fact]
    public async Task AlertasAbiertas_RecepcionPendiente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial);
        var transporte = await db.Transportes.SingleAsync();
        db.AsignacionesChofer.Add(new AsignacionChofer
        {
            EnvioId = envio.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = e.Chofer.ChoferInternoId,
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, EntregadoPorUsuarioId = UsuarioTransportacion,
            TokenQr = Guid.NewGuid(), FechaEntrega = DateTime.UtcNow.AddHours(-8), Resultado = ResultadoAsignacionChoferEnum.Confirmada,
            FechaEntregaDestino = DateTime.UtcNow.AddHours(-5), FechaAlertaRecepcion = DateTime.UtcNow.AddHours(-1), Activa = true
        });
        await db.SaveChangesAsync();

        var r = await Entregas(db, Filial()).ListarAlertasAbiertasAsync();

        var alerta = Assert.Single(r.Value!);
        Assert.Equal("RECEPCION_PENDIENTE", alerta.Tipo);
    }

    // El chofer dejó el envío en la sede y Transportación no lo confirma: la franja de alertas de
    // custodia lo muestra, igual que la recepción pendiente en la filial.
    [Fact]
    public async Task AlertasAbiertas_SedeSinConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionTransportacion);
        var sinAlertar = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionTransportacion);
        var transportes = await db.Transportes.OrderBy(x => x.TransporteId).ToListAsync();
        var entrega = DateTime.UtcNow.AddMinutes(-45);
        foreach (var (pendiente, transporte, alerta) in new[]
                 {
                     (envio, transportes[0], (DateTime?)DateTime.UtcNow.AddMinutes(-15)),
                     (sinAlertar, transportes[1], (DateTime?)null)
                 })
            db.AsignacionesChofer.Add(new AsignacionChofer
            {
                EnvioId = pendiente.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = e.Chofer.ChoferInternoId,
                EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, EntregadoPorUsuarioId = UsuarioTransportacion,
                TokenQr = Guid.NewGuid(), FechaEntrega = DateTime.UtcNow.AddHours(-3), Resultado = ResultadoAsignacionChoferEnum.Confirmada,
                FechaEntregaDestino = entrega, FechaAlertaRecepcion = alerta, Activa = true
            });
        await db.SaveChangesAsync();

        var r = await Entregas(db, Transportacion()).ListarAlertasAbiertasAsync();

        Assert.True(r.IsSuccess, r.Error);
        var a = Assert.Single(r.Value!);
        Assert.Equal((envio.EnvioId, "SEDE_SIN_CONFIRMAR", "Ramón Castillo", entrega), (a.EnvioId, a.Tipo, a.NombreChofer, a.Desde));
        Assert.Equal($"El chofer Ramón Castillo entregó {envio.NumeroEnvio} en la sede y Transportación no lo ha confirmado.", a.Mensaje);
    }

    [Fact]
    public async Task AlertasAbiertas_DesaparecenAlConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envio, token) = await EntregadoAsync(e);
        await Chofer(db).AbrirEntregaAsync(token, Telefono);
        (await db.AsignacionesChofer.SingleAsync()).FechaAlertaEscaneo = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Single((await Entregas(db, Filial()).ListarAlertasAbiertasAsync()).Value!);

        await Chofer(db).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync()
        }, Telefono);

        Assert.Empty((await Entregas(db, Filial()).ListarAlertasAbiertasAsync()).Value!);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(Envio, Guid)> EntregadoAsync(EscenarioCustodia e, IUserContext? quien = null)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var r = await Entregas(e.Db, quien ?? Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(r.IsSuccess, r.Error);
        return (envio, r.Value!.TokenQr);
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static EntregaChoferService Entregas(SistemaEnviosDbContext db, IUserContext u) => EntregaChoferServiceTests.Servicio(db, u);

    private static ChoferService Chofer(SistemaEnviosDbContext db, Guid? usuario = null) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(usuario ?? EscenarioCustodia.UsuarioChofer, "Chofer", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
