using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cuando el chofer deja un envío interno en la sede (RECIBIDO_TRANSPORTACION), quien tiene que
/// actuar es Trámite y Archivo: recogerlo y llevarlo a Tecnología. El aviso le llega a Trámite, no
/// a Tecnología, y se cierra solo cuando lo recoge. Los privados no pasan por Transportación y
/// siguen avisando a Tecnología.
/// </summary>
public sealed class AvisosTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);

    /// <summary>
    /// Que el chofer diga que lo dejó en la sede no basta: Trámite solo recoge lo que Transportación
    /// ya confirmó, así que el aviso sale al confirmar, no al pulsar el chofer.
    /// </summary>
    [Fact]
    public async Task EntregaChoferEnSede_TodaviaNoAvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        var r = await CambioDeChoferEnRutaTests.Choferes(db, CambioDeChoferEnRutaTests.ChoferRamon())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(await db.Notificaciones.Where(x => x.Tipo != AvisosDeCustodia.TipoPorRecibirEnSede).ToListAsync());
        Assert.Empty((await Campana(db, Tramite(db))).Items);
    }

    [Fact]
    public async Task EntregaChoferEnSede_NoAvisaATecnologiaNiATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await CambioDeChoferEnRutaTests.EnCaminoAsync(e), await CambioDeChoferEnRutaTests.EnCaminoAsync(e) };

        var r = await CambioDeChoferEnRutaTests.Choferes(db, CambioDeChoferEnRutaTests.ChoferRamon())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTecnologia));
        Assert.Empty((await Campana(db, Tecnologia(db))).Items);
        Assert.Equal(0, (await Campana(db, Tramite(db))).TotalItems);
    }

    /// <summary>El aviso a Trámite sale cuando Transportación confirma lo que el chofer dejó en la sede.</summary>
    [Fact]
    public async Task ConfirmacionDeTransportacion_AvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);
        Assert.True((await CambioDeChoferEnRutaTests.Choferes(db, CambioDeChoferEnRutaTests.ChoferRamon())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota)).IsSuccess);

        var r = await RecepcionSedeConfirmarTests.Servicio(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [envio]), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = Assert.Single(await db.Notificaciones.Where(x => x.Tipo != AvisosDeCustodia.TipoPorRecibirEnSede).ToListAsync());
        Assert.Equal("ENVIO_DISPONIBLE_TRAMITE", aviso.Tipo);
        Assert.Equal("TRAMITE", aviso.DestinatarioRol);
        Assert.Equal("Equipos por recoger en Transportación", aviso.Titulo);
        Assert.Equal($"El envío {envio.NumeroEnvio} llegó a Transportación y está listo para que Trámite y Archivo lo recoja.", aviso.Mensaje);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal(envio.EnvioId, Assert.Single((await Campana(db, Tramite(db))).Items).EnvioId);
    }

    [Fact]
    public async Task RespaldoEntregaEnSede_AvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await CambioDeChoferEnRutaTests.EnCaminoAsync(e);

        // El chofer no pudo marcarlo: Transportación lo recibe en su nombre, con motivo.
        var r = await RecepcionSedeConfirmarTests.Servicio(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, [envio],
                motivo: "El chofer se quedó sin batería."), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = Assert.Single(await db.Notificaciones.ToListAsync());
        Assert.Equal((AvisosDeCustodia.TipoDisponibleParaTramite, AvisosDeCustodia.DestinoTramite), (aviso.Tipo, aviso.DestinatarioRol));
    }

    [Fact]
    public async Task LlegadaSinChofer_DelFlujoAnterior_AvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Estados(db).RegistrarLlegadaTecnologiaAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = Assert.Single(await db.Notificaciones.ToListAsync());
        Assert.Equal((AvisosDeCustodia.TipoDisponibleParaTramite, AvisosDeCustodia.DestinoTramite), (aviso.Tipo, aviso.DestinatarioRol));
    }

    [Fact]
    public async Task LlegadaPrivada_AvisaATecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        db.TransicionesEstadoEnvio.Add(new TransicionEstadoEnvio
        {
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId,
            EstadoDestinoId = e.Estados[EstadoEnvioCodigos.EnEsperaDeTecnologia].EstadoEnvioId,
            Activo = true
        });
        await db.SaveChangesAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, privado: true);

        var r = await Estados(db).RegistrarLlegadaTecnologiaAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = Assert.Single(await db.Notificaciones.ToListAsync());
        Assert.Equal((AvisosDeCustodia.TipoDisponibleParaTecnologia, AvisosDeCustodia.DestinoTecnologia), (aviso.Tipo, aviso.DestinatarioRol));
    }

    [Fact]
    public async Task Bandeja_Tramite_SoloSusAvisos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var porRecoger = await e.EnvioEnTransportacionAsync();
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(porRecoger, DateTime.UtcNow));
        // Lo de los demás: Tecnología, Transportación y la filial.
        var enTecnologia = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(enTecnologia, DateTime.UtcNow));
        var conProblema = await e.EnvioAsync(EstadoEnvioCodigos.IncidenciaEnTransportacion);
        db.Notificaciones.Add(AvisosDeCustodia.ProblemaEnRuta(conProblema, "Ramón Castillo", "Retraso", "Goma ponchada.", DateTime.UtcNow));
        var pendiente = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial);
        db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(pendiente.EnvioId, AvisosDeCustodia.TipoRecepcionPendiente,
            "Recepción pendiente", "La filial no ha verificado.", DateTime.UtcNow));
        await db.SaveChangesAsync();

        var tramite = await Campana(db, Tramite(db));

        var unico = Assert.Single(tramite.Items);
        Assert.Equal(porRecoger.EnvioId, unico.EnvioId);
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTramite, unico.Tipo);
        // Y a Tecnología no le llega el de Trámite.
        Assert.DoesNotContain((await Campana(db, Tecnologia(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite);
    }

    [Fact]
    public async Task Bandeja_Global_VeAvisosDeTramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var porRecoger = await e.EnvioEnTransportacionAsync();
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(porRecoger, DateTime.UtcNow));
        await db.SaveChangesAsync();

        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()));

        var aviso = Assert.Single(global.Items);
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTramite, aviso.Tipo);
        Assert.True(aviso.Pendiente);
    }

    [Fact]
    public async Task AvisoTramite_SeCierraAlRecoger()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(envio, DateTime.UtcNow));
        await db.SaveChangesAsync();
        Assert.Single((await Campana(db, Tramite(db))).Items);

        // Trámite lo recogió: lo que avisaba ya no es cierto.
        var recargado = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTramiteArchivo].EstadoEnvioId;
        await db.SaveChangesAsync();

        Assert.Empty((await Campana(db, Tramite(db))).Items);
        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });
        Assert.False(Assert.Single(global.Items).Pendiente);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo)]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia)]
    public async Task AvisoTecnologia_PendienteMientrasEsperaATecnologia(string estado)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(estado);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, DateTime.UtcNow));
        await db.SaveChangesAsync();

        Assert.Equal(envio.EnvioId, Assert.Single((await Campana(db, Tecnologia(db))).Items).EnvioId);

        var recargado = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
        await db.SaveChangesAsync();

        Assert.Empty((await Campana(db, Tecnologia(db))).Items);
    }

    /// <summary>
    /// El privado no pasa por Transportación ni por Trámite: su llegada lo deja en
    /// ESPERA_TECNOLOGIA con el aviso a Tecnología, que tiene que verse en la campana.
    /// </summary>
    [Fact]
    public async Task AvisoPrivado_EnEsperaDeTecnologia_EstaPendiente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnEsperaDeTecnologia, privado: true);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, DateTime.UtcNow));
        await db.SaveChangesAsync();

        var aviso = Assert.Single((await Campana(db, Tecnologia(db))).Items);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTecnologia, aviso.Tipo);
        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });
        Assert.True(Assert.Single(global.Items).Pendiente);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTecnologia)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia)]
    public async Task AvisoPrivado_AlRecibir_DejaDeEstarPendiente(string final)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnEsperaDeTecnologia, privado: true);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, DateTime.UtcNow));
        await db.SaveChangesAsync();

        var recargado = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[final].EstadoEnvioId;
        await db.SaveChangesAsync();

        Assert.Empty((await Campana(db, Tecnologia(db))).Items);
        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });
        Assert.False(Assert.Single(global.Items).Pendiente);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(
        SistemaEnviosDbContext db, IUserContext u, ConsultarMisNotificacionesRequest? filtro = null)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(filtro ?? new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static IUserContext Tramite(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(EscenarioCustodia.UsuarioTramite, "Auxiliar de Archivo", EscenarioCustodia.FilialExternaId, RolTramite);
    }

    private static IUserContext Tecnologia(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == "Soporte Técnico"))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "Soporte Técnico", Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), "Soporte Técnico", 1, "Soporte Técnico");
    }

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(Guid.NewGuid());
        return new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }
}
