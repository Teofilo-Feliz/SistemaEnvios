using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cada alerta de custodia llega a la campana de la filial del envío y a la de Transportación. El
/// aviso se cierra solo cuando el problema se resuelve, igual que los de Tecnología: lo cierra el
/// trabajo hecho, no un "ya lo vi".
/// </summary>
public sealed class NotificacionesCustodiaTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000d1");

    [Fact]
    public async Task EscaneoSinConfirmar_AvisaALaFilialYATransportacion_UnaVez()
    {
        var (e, _) = await EscaneadoSinConfirmarAsync();

        await Procesar(e.Db);
        await Procesar(e.Db);

        var avisos = await e.Db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoEscaneoSinConfirmar).ToListAsync();
        Assert.Equal(["FILIAL", "TRANSPORTACION"], avisos.Select(x => x.DestinatarioRol).Order());
        Assert.All(avisos, x => Assert.Contains("Ramón Castillo", x.Mensaje));
    }

    [Fact]
    public async Task QrVencido_AvisaALaFilialYATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EntregarAsync(e);
        // Entregado hace 25 h con un QR de 24 h: el vencimiento guardado también se corre.
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        asignacion.FechaEntrega = DateTime.UtcNow.AddHours(-25);
        asignacion.VenceQr = asignacion.FechaEntrega.AddHours(24);
        await db.SaveChangesAsync();

        await Procesar(db);

        var avisos = await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoQrVencido).ToListAsync();
        Assert.Equal(["FILIAL", "TRANSPORTACION"], avisos.Select(x => x.DestinatarioRol).Order());
        Assert.All(avisos, x => Assert.Contains("volvió a la filial Filial La Vega", x.Mensaje));
        Assert.All(avisos, x => Assert.Equal(envio.EnvioId, x.EnvioId));
    }

    [Fact]
    public async Task RecepcionPendiente_AvisaALaFilialYATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        await VueltaEntregadaEnFilialAsync(e, hace: TimeSpan.FromHours(5));

        await Procesar(db);

        var avisos = await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoRecepcionPendiente).ToListAsync();
        Assert.Equal(["FILIAL", "TRANSPORTACION"], avisos.Select(x => x.DestinatarioRol).Order());
    }

    [Fact]
    public async Task Campana_LaFilialVeLasDeSuFilial_YTransportacionLasSuyas()
    {
        var (e, _) = await EscaneadoSinConfirmarAsync();
        var otra = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        e.Db.Ubicaciones.Add(otra);
        await e.Db.SaveChangesAsync();
        var ajeno = await EntregarAsync(e);
        ajeno.UbicacionOrigenId = otra.UbicacionId;
        foreach (var a in e.Db.AsignacionesChofer) a.FechaPrimerEscaneo = DateTime.UtcNow.AddMinutes(-20);
        await e.Db.SaveChangesAsync();
        await Procesar(e.Db);

        var filial = await Campana(e.Db, Filial());
        var transportacion = await Campana(e.Db, Transportacion());

        var suyo = Assert.Single(filial.Items);
        Assert.NotEqual(ajeno.EnvioId, suyo.EnvioId);
        Assert.Equal(2, transportacion.TotalItems);
        Assert.All(transportacion.Items, x => Assert.Equal("TRANSPORTACION", x.DestinatarioRol));
    }

    [Fact]
    public async Task Campana_ElAvisoDeEscaneoSeCierraAlConfirmar()
    {
        var (e, envio) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        Assert.Single((await Campana(e.Db, Filial())).Items);

        var token = (await e.Db.AsignacionesChofer.SingleAsync()).TokenQr;
        var r = await Chofer(e.Db).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = await e.Db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync()
        }, new DatosDispositivo(null, null, null, null));
        Assert.True(r.IsSuccess, r.Error);

        Assert.Empty((await Campana(e.Db, Filial())).Items);
        Assert.Empty((await Campana(e.Db, Transportacion())).Items);
    }

    [Fact]
    public async Task Campana_ElAvisoDeVencimientoSeCierraAlEntregarDeNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EntregarAsync(e);
        // Entregado hace 25 h con un QR de 24 h: el vencimiento guardado también se corre.
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        asignacion.FechaEntrega = DateTime.UtcNow.AddHours(-25);
        asignacion.VenceQr = asignacion.FechaEntrega.AddHours(24);
        await db.SaveChangesAsync();
        await Procesar(db);
        Assert.Single((await Campana(db, Filial())).Items);

        await Task.Delay(5);
        var otra = await EntregaChoferServiceTests.Servicio(db, Filial()).EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(otra.IsSuccess, otra.Error);

        Assert.Empty((await Campana(db, Filial())).Items);
    }

    [Fact]
    public async Task Campana_Tecnologia_SoloVeLoDeTecnologia()
    {
        var (e, _) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        var porRetirar = await AvisoATecnologiaAsync(e);

        var tecnologia = await Campana(e.Db, Tecnologia(e.Db));

        var unico = Assert.Single(tecnologia.Items);
        Assert.Equal(porRetirar.EnvioId, unico.EnvioId);
        Assert.Equal("TECNOLOGIA", unico.DestinatarioRol);
    }

    [Fact]
    public async Task Campana_Global_VeTodas_SinDuplicarLasDeCustodia()
    {
        // El superadministrador ve lo de Tecnología y lo de custodia. Cada alerta de custodia se
        // guarda dos veces (filial y Transportación): a él le llega una sola.
        var (e, _) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        await AvisoATecnologiaAsync(e);

        var global = await Campana(e.Db, Global());

        Assert.Equal(2, global.TotalItems);
        Assert.Equal([AvisosDeCustodia.TipoEscaneoSinConfirmar, AvisosDeCustodia.TipoDisponibleParaTecnologia],
            global.Items.Select(x => x.Tipo).Order());
        Assert.All(global.Items, x => Assert.True(x.Pendiente));
    }

    [Fact]
    public async Task Global_FiltraPorTipoYPorNumeroDeEnvio()
    {
        var (e, envio) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        var porRetirar = await AvisoATecnologiaAsync(e);

        var porTipo = await Campana(e.Db, Global(), new() { Tipo = AvisosDeCustodia.TipoDisponibleParaTecnologia });
        var porNumero = await Campana(e.Db, Global(), new() { Buscar = envio.NumeroEnvio });

        Assert.Equal(porRetirar.EnvioId, Assert.Single(porTipo.Items).EnvioId);
        Assert.Equal(envio.EnvioId, Assert.Single(porNumero.Items).EnvioId);
    }

    [Fact]
    public async Task Global_PuedeVerLasYaResueltas_MarcadasComoTales()
    {
        var (e, envio) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        var token = (await e.Db.AsignacionesChofer.SingleAsync()).TokenQr;
        var r = await Chofer(e.Db).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = await e.Db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync()
        }, new DatosDispositivo(null, null, null, null));
        Assert.True(r.IsSuccess, r.Error);

        var pendientes = await Campana(e.Db, Global());
        var todas = await Campana(e.Db, Global(), new() { IncluirResueltas = true });

        Assert.Empty(pendientes.Items);
        Assert.False(Assert.Single(todas.Items).Pendiente);
    }

    [Fact]
    public async Task IncluirResueltas_SoloAplicaAlGlobal()
    {
        var (e, envio) = await EscaneadoSinConfirmarAsync();
        await Procesar(e.Db);
        var token = (await e.Db.AsignacionesChofer.SingleAsync()).TokenQr;
        await Chofer(e.Db).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = await e.Db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync()
        }, new DatosDispositivo(null, null, null, null));

        Assert.Empty((await Campana(e.Db, Filial(), new() { IncluirResueltas = true })).Items);
        Assert.Empty((await Campana(e.Db, Transportacion(), new() { IncluirResueltas = true })).Items);
    }

    [Theory]
    [InlineData("FILIAL")]
    [InlineData("TRANSPORTACION")]
    public async Task ListadoPorRol_SoloSirveParaTecnologia(string rol)
    {
        // Pedir el rol por parámetro dejaría a cualquiera leer los avisos de otra filial.
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var u = Filial();

        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarAsync(new Application.DTOs.Notificaciones.ConsultarNotificacionesRequest { Rol = rol });

        Assert.Equal(Application.Common.ErrorType.Forbidden, r.ErrorType);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(EscenarioCustodia, Envio)> EscaneadoSinConfirmarAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EntregarAsync(e);
        (await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo = DateTime.UtcNow.AddMinutes(-20);
        await db.SaveChangesAsync();
        return (e, envio);
    }

    private static async Task<Envio> EntregarAsync(EscenarioCustodia e)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var r = await EntregaChoferServiceTests.Servicio(e.Db, FakeUserContext.Global(UsuarioTransportacion))
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(r.IsSuccess, r.Error);
        return envio;
    }

    private static async Task VueltaEntregadaEnFilialAsync(EscenarioCustodia e, TimeSpan hace)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial);
        var transporte = await e.Db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        e.Db.AsignacionesChofer.Add(new AsignacionChofer
        {
            EnvioId = envio.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = e.Chofer.ChoferInternoId,
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, EntregadoPorUsuarioId = UsuarioTransportacion,
            TokenQr = Guid.NewGuid(), FechaEntrega = DateTime.UtcNow.AddHours(-8), FechaConfirmacion = DateTime.UtcNow.AddHours(-8),
            Resultado = ResultadoAsignacionChoferEnum.Confirmada, FechaEntregaDestino = DateTime.UtcNow - hace, Activa = true
        });
        await e.Db.SaveChangesAsync();
    }

    private static Task Procesar(SistemaEnviosDbContext db) =>
        ProcesadorAlertasCustodiaTests.Procesador(db, TimeProvider.System).RevisarAsync(default);

    private static async Task<PaginaResponse<Application.DTOs.Notificaciones.NotificacionResponse>> Campana(
        SistemaEnviosDbContext db, IUserContext u, Application.DTOs.Notificaciones.ConsultarMisNotificacionesRequest? filtro = null)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(filtro ?? new Application.DTOs.Notificaciones.ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static async Task<Envio> AvisoATecnologiaAsync(EscenarioCustodia e)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion);
        e.Db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, DateTime.UtcNow));
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static IUserContext Global() => FakeUserContext.Global(UsuarioTransportacion);

    private static IUserContext Tecnologia(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == "Soporte Técnico"))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "Soporte Técnico", Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), "Soporte Técnico", 1, "Soporte Técnico");
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static ChoferService Chofer(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new Application.Validators.Custodia.ConfirmarEntregaRequestValidator(),
            new Application.Validators.Custodia.RechazarEntregaRequestValidator());
}
