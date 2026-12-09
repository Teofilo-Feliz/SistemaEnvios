using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Quien tiene el envío (la filial en la ida, Transportación en la vuelta) se lo entrega al chofer:
/// el envío pasa a ENTREGADO_CHOFER y nace una asignación pendiente con su token de QR. La
/// responsabilidad no cambia de manos hasta que el chofer confirme.
/// </summary>
public sealed class EntregaChoferServiceTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000001");

    [Fact]
    public async Task Estado_QrSinEscanear_TraeSuFechaDeVencimiento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(r.Value!.FechaEntrega.AddHours(24), r.Value.FechaVencimiento);
    }

    [Fact]
    public async Task Entregar_GuardaVenceQrConSuParametro_YUnCambioPosteriorNoLoMueve()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        // Cada código con un tiempo distinto: el QR del chofer usa el suyo, no el de la sede ni el de Tecnología.
        await FijarAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, 45);
        await FijarAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, 90);
        await FijarAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, 120);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var entrega = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(entrega.IsSuccess, entrega.Error);
        var asignacion = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(asignacion.FechaEntrega.AddMinutes(45), asignacion.VenceQr);
        Assert.Equal(asignacion.VenceQr, entrega.Value!.FechaVencimiento);

        await FijarAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, 600);
        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(asignacion.FechaEntrega.AddMinutes(45), r.Value!.FechaVencimiento);
    }

    [Fact]
    public async Task Estado_AsignacionSinVenceQr_UsaElParametroVigente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        // Una asignación de antes de la columna.
        (await db.AsignacionesChofer.SingleAsync()).VenceQr = null;
        await db.SaveChangesAsync();
        await FijarAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, 90);

        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(r.Value!.FechaEntrega.AddMinutes(90), r.Value.FechaVencimiento);
    }

    private static async Task FijarAsync(SistemaEnviosDbContext db, string codigo, int valor)
    {
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == codigo)).Valor = valor;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Estado_QrEscaneadoOConfirmado_NoVencePorTiempo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        (await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Null(r.Value!.FechaVencimiento);
    }

    [Fact]
    public async Task Entregar_Ida_DejaEntregadoAChoferConAsignacionPendiente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.True(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, asignacion.Resultado);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, asignacion.EstadoOrigenId);
        Assert.Equal(e.Chofer.ChoferInternoId, asignacion.ChoferInternoId);
        Assert.NotEqual(Guid.Empty, asignacion.TokenQr);
        Assert.Equal(asignacion.TokenQr, r.Value!.TokenQr);
        Assert.Equal(2, r.Value.EquiposTotales);
        Assert.Equal("Ramón Castillo", r.Value.NombreChofer);
        Assert.NotNull((await db.TransportesInternos.SingleAsync()).FechaEntregaTransportacion);
    }

    [Fact]
    public async Task Entregar_Vuelta_DesdeEnTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);

        var r = await Servicio(db, Transportacion()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, (await db.AsignacionesChofer.SingleAsync()).EstadoOrigenId);
    }

    [Fact]
    public async Task Entregar_SinEquipos_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, equipos: 0);

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Empty(db.AsignacionesChofer);
    }

    [Fact]
    public async Task Entregar_TransportePrivado_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial, privado: true);

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Entregar_EstadoQueNoEsDeSalida_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Servicio(db, Global()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El envío no está listo para entregarse al chofer.", r.Error);
    }

    [Fact]
    public async Task Entregar_DosVeces_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Single(db.AsignacionesChofer);
    }

    [Fact]
    public async Task Entregar_RegistraEventoEntregaAChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest { Observaciones = "Caja sellada." });

        var evento = await db.EventosCustodia.SingleAsync();
        Assert.Equal(TiposEventoCustodia.EntregaAChofer, evento.Tipo);
        Assert.Equal(EscenarioCustodia.UsuarioFilial, evento.UsuarioId);
        Assert.Equal(e.Chofer.ChoferInternoId, evento.ChoferInternoId);
        Assert.Equal("Caja sellada.", evento.Observaciones);
        Assert.NotNull(evento.AsignacionChoferId);
    }

    [Fact]
    public async Task Entregar_ChoferSinUsuario_DevuelveAviso()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        e.Chofer.UsuarioId = null;
        await db.SaveChangesAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.ChoferVinculado);
    }

    [Fact]
    public async Task Entregar_FilialAjena_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        db.Ubicaciones.Add(new Domain.Entities.Ubicacion { Nombre = "Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 99, Tipo = TipoUbicacionEnum.Filial, Activo = true });
        await db.SaveChangesAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var otraFilial = FakeUserContext.ConRoles(Guid.NewGuid(), "Administrador de Filial", 99, "Administrador de Filial");

        var r = await Servicio(db, otraFilial).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    /// <summary>
    /// En la vuelta el envío está físicamente en Transportación: la filial de destino lo alcanza
    /// (es su envío) pero no puede entregarlo a nadie.
    /// </summary>
    [Fact]
    public async Task Entregar_VueltaPorFilialDestino_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);

        var r = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("En la vuelta, quien entrega el envío al chofer es Transportación.", r.Error);
        Assert.Empty(db.AsignacionesChofer);
    }

    [Fact]
    public async Task Entregar_EnvioYaAcargoDelChofer_ConflictoConMensajeClaro()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await db.SaveChangesAsync();

        var r = await Servicio(db, Global()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El envío ya está a cargo del chofer.", r.Error);
    }

    [Fact]
    public async Task Estado_SinAsignacion_DevuelveNull()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Null(r.Value);
    }

    [Fact]
    public async Task Estado_DevuelveLaUltimaAsignacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await Servicio(db, Filial()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(entrega.Value!.TokenQr, r.Value!.TokenQr);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, r.Value.Resultado);
    }

    [Fact]
    public async Task CambiarChofer_EnEntregadoAChofer_ReemplazaAsignacionYCambiaToken()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        var transporte = await db.Transportes.SingleAsync();

        var r = await Transportes(db, Filial()).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId,
            TipoTransporteId = e.TipoInterno.TipoTransporteId,
            ChoferInternoId = e.OtroChofer.ChoferInternoId
        });

        Assert.True(r.IsSuccess, r.Error);
        var asignaciones = await db.AsignacionesChofer.OrderBy(x => x.AsignacionChoferId).ToListAsync();
        Assert.Equal(2, asignaciones.Count);
        Assert.Equal(ResultadoAsignacionChoferEnum.Reemplazada, asignaciones[0].Resultado);
        Assert.False(asignaciones[0].Activa);
        Assert.True(asignaciones[1].Activa);
        Assert.Equal(e.OtroChofer.ChoferInternoId, asignaciones[1].ChoferInternoId);
        Assert.NotEqual(entrega.Value!.TokenQr, asignaciones[1].TokenQr);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.NotNull((await db.TransportesInternos.SingleAsync()).FechaEntregaTransportacion);
    }

    [Fact]
    public async Task CambiarChofer_EnEntregadoAChofer_AlChoferDeUnoMismo_SeRechaza()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        var transporte = await db.Transportes.SingleAsync();
        var elOtroChofer = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioOtroChofer, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Transportes(db, elOtroChofer).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId,
            TipoTransporteId = e.TipoInterno.TipoTransporteId,
            ChoferInternoId = e.OtroChofer.ChoferInternoId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("usted mismo", r.Error);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.ChoferInternoId);
    }

    /// <summary>
    /// Sin asignación previa (envío migrado), el origen se deduce de la dirección. Antes quedaba
    /// ENTREGADO_CHOFER como origen, y un rechazo posterior no tenía a dónde volver.
    /// </summary>
    [Fact]
    public async Task CambiarChofer_SinAsignacionPrevia_OrigenSegunLaDireccion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var transporte = await db.Transportes.SingleAsync();

        var r = await Transportes(db, Global()).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId,
            TipoTransporteId = e.TipoInterno.TipoTransporteId,
            ChoferInternoId = e.OtroChofer.ChoferInternoId
        });

        Assert.True(r.IsSuccess, r.Error);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, asignacion.EstadoOrigenId);
    }

    [Fact]
    public async Task CambiarAPrivado_EnEntregadoAChofer_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        var transporte = await db.Transportes.SingleAsync();
        // Un parentesco válido del catálogo: lo que se prueba es el estado, no los datos del privado.
        db.Parentescos.Add(new Domain.Entities.Parentesco { Nombre = "P", Orden = 1, Activo = true });
        await db.SaveChangesAsync();

        var r = await Transportes(db, Filial()).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId,
            TipoTransporteId = e.TipoPrivado.TipoTransporteId,
            NombreResponsable = "R", Parentesco = "P", DocumentoResponsable = "00112345678", PlacaVehiculo = "A1"
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task AsignarChoferVuelta_YaNoPasaATransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial, conTransporte: false);

        var r = await Transportes(db, Transportacion()).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = envio.EnvioId, TipoTransporteId = e.TipoInterno.TipoTransporteId, ChoferInternoId = e.Chofer.ChoferInternoId
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EnFilial)]
    [InlineData(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.IncidenciaEnTransportacion)]
    public async Task CambiarEstadoAMano_DesdeEstadoDeCustodia_Conflicto(string origen, string destino)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(origen);

        var r = await Estados(db, Global()).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[destino].EstadoEnvioId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(e.Estados[origen].EstadoEnvioId, (await e.RecargarAsync(envio)).EstadoEnvioId);
    }

    /// <summary>
    /// Marcar como "despachado por transporte privado" un envío que va con chofer interno lo
    /// sacaría a ruta sin QR, sin confirmación del chofer y sin ningún evento de custodia.
    /// </summary>
    [Fact]
    public async Task CambiarEstadoAMano_ADespachoPrivadoConTransporteInterno_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var r = await Estados(db, Filial()).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId,
            EstadoDestinoId = e.Estados[EstadoEnvioCodigos.DespachadoTransportePrivado].EstadoEnvioId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    /// <summary>
    /// En tránsito con un chofer a cargo, el estado solo lo mueven la entrega del chofer, la
    /// recepción o una incidencia: a mano se saltaría la custodia (revisión de la Fase 2).
    /// </summary>
    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTransportacion)]
    [InlineData(EstadoEnvioCodigos.IncidenciaEnTransportacion)]
    public async Task CambiarEstadoAMano_ConChoferACargo_Conflicto(string destino)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await db.SaveChangesAsync();

        var r = await Estados(db, Global()).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[destino].EstadoEnvioId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    /// <summary>En la vuelta el envío está en Transportación: la filial de destino no cambia el chofer.</summary>
    [Fact]
    public async Task CambiarChofer_VueltaPorFilialDestino_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);
        await Servicio(db, Transportacion()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        var transporte = await db.Transportes.SingleAsync();

        var r = await Transportes(db, Filial()).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoInterno.TipoTransporteId,
            ChoferInternoId = e.OtroChofer.ChoferInternoId
        });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(e.Chofer.ChoferInternoId, (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).ChoferInternoId);
    }

    [Fact]
    public async Task CambiarEstadoAMano_ARecibidoFilialSinRecepcion_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial);

        var r = await Estados(db, Global()).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[EstadoEnvioCodigos.RecibidoEnFilial].EstadoEnvioId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Entregar_QuienEntregaEsElMismoUsuarioDelChofer_SeRechaza()
    {
        // Sin esto una sola persona podía entregarse los equipos y confirmarlos ella misma: la
        // custodia quedaba "firmada" por las dos partes sin que hubiera dos personas.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var elMismoChofer = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioChofer, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Servicio(db, elMismoChofer).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("usted mismo", r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(db.AsignacionesChofer);
    }

    internal static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static IUserContext Global() => FakeUserContext.Global(UsuarioTransportacion);

    internal static EntregaChoferService Servicio(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, Transportes(db, usuario), SemaforoDePrueba.Crear(db));

    private static TransporteService Transportes(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
            usuario, AlcanceDePrueba.Crear(db, usuario));

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario));
}
