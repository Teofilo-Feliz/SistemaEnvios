using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Revisión final de Trámite y Archivo: los pasos de Trámite no se mueven a mano, un envío con
/// todos sus equipos "Falta" tiene dueño (Tecnología) y no se reporta dos veces, Global consulta
/// la bandeja de Trámite, y el daño visto al recoger llega a la recepción de Tecnología.
/// </summary>
public sealed class RevisionFinalTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string RolTecnologia = "Soporte Técnico";
    private const string Ana = "Ana Mercedes Peña";
    private const string NoAMano = "Este paso lo registra Trámite y Archivo desde su pantalla, o Tecnología al recibir.";
    private static readonly Guid UsuarioTecnologia = Guid.Parse("7ec07ec0-0000-4000-8000-000000000011");
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    // ---- Important 1: los pasos de Trámite no se cambian a mano ---------------------------------

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia)]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.EnProcesoDeRevision)]
    public async Task CambioManual_HaciaODesdeTramite_Rechazado(string origen, string destino)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // ENTREGADO_TECNOLOGIA -> EN_REVISION no está en el catálogo de prueba: se agrega para
        // probar que es el guardia, y no la falta de transición, lo que lo rechaza.
        if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == e.Estados[origen].EstadoEnvioId
                && x.EstadoDestinoId == e.Estados[destino].EstadoEnvioId))
        {
            db.TransicionesEstadoEnvio.Add(new TransicionEstadoEnvio
            {
                EstadoOrigenId = e.Estados[origen].EstadoEnvioId,
                EstadoDestinoId = e.Estados[destino].EstadoEnvioId,
                Activo = true
            });
            await db.SaveChangesAsync();
        }
        var envio = await e.EnvioAsync(origen);

        var r = await Estados(db).CambiarAsync(new CambiarEstadoEnvioRequest
        { EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[destino].EstadoEnvioId });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(NoAMano, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(origen, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId).ToListAsync());
    }

    [Fact]
    public async Task CambioManual_OtrosPasos_SiguenPermitidos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Estados(db).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId,
            EstadoDestinoId = e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion].EstadoEnvioId
        });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, false)]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia, true)]
    public async Task Atajo_SinTrasladoActivo_NoRegistraEntregaDeTramite(string estado, bool conDano)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // Quedó en un paso de Trámite sin traslado (dato viejo o movido a mano antes del guardia).
        // La recepción individual ya no lo recibe; «Recibir de Trámite» sí, desde la PC con motivo.
        var envio = await e.EnvioAsync(estado);
        var antes = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        Assert.Equal(ErrorType.Conflict, antes.ErrorType);
        var soporte = RecepcionTramiteConsultaTests.Servicio(db);

        var pendientes = await soporte.ObtenerPendientesAsync();
        var r = await soporte.RecibirAsync(await SinTrasladoDesdeLaPcAsync(db, envio, "Quedó sin traslado.", conDano), Pc);

        var listado = Assert.Single(pendientes.Value!.SinDeclarar);
        Assert.Equal((envio.EnvioId, "Trámite y Archivo", 2), (listado.EnvioId, listado.EntregadoPor, listado.Equipos.Count));
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(conDano ? EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia : EstadoEnvioCodigos.RecibidoPorTecnologia,
            (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        // No se inventa una entrega de Trámite ni un traslado.
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite);
        Assert.Equal("Recibido en Tecnología por Pedro Soporte (sin el código de Trámite: Quedó sin traslado.).", evento.Observaciones);
        Assert.Equal(conDano ? EstadoRecepcionEnum.CompletadaConIncidencia : EstadoRecepcionEnum.Completada,
            (await db.Recepciones.SingleAsync()).EstadoRecepcion);
        if (conDano)
        {
            Assert.Equal("Dañado al recibir en Tecnología de Trámite y Archivo: Pantalla rota.", (await db.Incidencias.SingleAsync()).Descripcion);
            Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).ToListAsync());
        }
        Assert.Empty((await RecepcionTramiteConsultaTests.Servicio(db).ObtenerPendientesAsync()).Value!.SinDeclarar);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo)]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia)]
    public async Task Atajo_SinTrasladoActivo_SoloDesdeLaPcConMotivo(string estado)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(estado);
        // Una entrega real con su QR y su código vigentes, para que el lote exista.
        var otro = await e.EnvioEnTransportacionAsync(1);
        await RecepcionTramiteConsultaTests.RecogerAsync(db, RecepcionTramiteConsultaTests.Tramite(db), otro);
        var lote = await RecepcionTramiteConsultaTests.EntregarAsync(db, RecepcionTramiteConsultaTests.Tramite(db), otro);
        var soporte = RecepcionTramiteConsultaTests.Servicio(db);
        var pedido = await SinTrasladoDesdeLaPcAsync(db, envio, null, conDano: false);

        var conQr = await soporte.RecibirAsync(new RecibirDeTramiteRequest { Via = ViaRecepcionTramiteEnum.Qr, Token = lote.Token, Envios = pedido.Envios }, Pc);
        var conCodigo = await soporte.RecibirAsync(new RecibirDeTramiteRequest { Via = ViaRecepcionTramiteEnum.Codigo, Codigo = lote.Codigo, Envios = pedido.Envios }, Pc);
        var sinMotivo = await soporte.RecibirAsync(pedido, Pc);

        Assert.Equal(ErrorType.Validation, conQr.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no es de esta entrega.", conQr.Error);
        Assert.Equal(ErrorType.Validation, conCodigo.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no es de esta entrega.", conCodigo.Error);
        Assert.Equal(ErrorType.Validation, sinMotivo.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Equal(estado, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.Recepciones.ToListAsync());
    }

    private static readonly DatosDispositivo Pc = new("10.0.0.8", "Firefox", null, null);

    /// <summary>Todos los equipos del envío, el primero dañado si se pide, vía SinQr con el motivo dado.</summary>
    private static async Task<RecibirDeTramiteRequest> SinTrasladoDesdeLaPcAsync(SistemaEnviosDbContext db, Envio envio, string? motivo, bool conDano)
    {
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        return new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.SinQr,
            Motivo = motivo,
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [.. lineas.Select((x, i) => conDano && i == 0
                        ? new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota." }
                        : new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                }
            ]
        };
    }

    // ---- Todos "Falta": el envío sigue igual, con la incidencia --------------------------------------

    [Fact]
    public async Task TodosFaltan_SeRecogeYNoSeMandaATecnologiaPorRespaldo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);

        var r = await Tramite(db).RecogerAsync(await TodoFaltaAsync(db, envio), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.NumeroEnvio], r.Value!.Recogidos);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.DestinatarioRol == AvisosDeCustodia.DestinoTecnologia));
    }

    [Fact]
    public async Task TodosFaltan_AvisosDeTramite_DejanDeEstarPendientes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var otro = await e.EnvioEnTransportacionAsync(1);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(envio, DateTime.UtcNow));
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(envio, 4, DateTime.UtcNow));
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(otro, DateTime.UtcNow));
        await db.SaveChangesAsync();
        Assert.Equal(3, (await Campana(db, TramiteUsuario(db))).TotalItems);

        Assert.True((await Tramite(db).RecogerAsync(await TodoFaltaAsync(db, envio), Telefono)).IsSuccess);

        // Lo recogió: ya no está por recoger. Solo queda el del otro envío.
        var tramite = await Campana(db, TramiteUsuario(db));
        Assert.Equal([otro.EnvioId], tramite.Items.Select(x => x.EnvioId));
        Assert.Empty((await Campana(db, TecnologiaUsuario(db))).Items);
    }

    /// <summary>
    /// Los avisos "sin equipos para recoger" que ya están en la base (antes del cambio) se cierran
    /// cuando Tecnología recibe el envío, como cualquier aviso suyo.
    /// </summary>
    [Fact]
    public async Task AvisoSinEquiposAntiguo_SeCierraAlRecibirTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        db.Notificaciones.Add(new Notificacion
        {
            EnvioId = envio.EnvioId, Tipo = AvisosDeCustodia.TipoSinEquiposParaRecoger, Titulo = "Envío sin equipos para recoger",
            Mensaje = "Aviso antiguo.", DestinatarioRol = AvisosDeCustodia.DestinoTecnologia, FechaCreacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        Assert.Single((await Campana(db, TecnologiaUsuario(db))).Items);

        var recargado = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia].EstadoEnvioId;
        await db.SaveChangesAsync();

        Assert.Empty((await Campana(db, TecnologiaUsuario(db))).Items);
    }

    [Fact]
    public async Task TodosFaltan_SegundoIntento_YaLoRecogio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        Assert.True((await Tramite(db).RecogerAsync(await TodoFaltaAsync(db, envio), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var otraVez = await Tramite(db).RecogerAsync(await TodoFaltaAsync(db, envio), Telefono);

        Assert.Equal(ErrorType.Conflict, otraVez.ErrorType);
        Assert.Contains("ya lo recogió", otraVez.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(2, await db.Incidencias.CountAsync(x => x.EnvioId == envio.EnvioId));
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.FaltanteEnRecogida).ToListAsync());
        Assert.Single(await db.TrasladosTramite.ToListAsync());
    }

    // ---- Minor 1: Global consulta, la filial no ---------------------------------------------------

    [Fact]
    public async Task Historial_Global_PuedeConsultar_FilialNo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var global = await Tramite(db, rol: "Programador Senior").ObtenerHistorialAsync(null, null);
        var filial = await Tramite(db, rol: "Administrador de Filial").ObtenerHistorialAsync(null, null);

        Assert.True(global.IsSuccess, global.Error);
        Assert.Equal(ErrorType.Forbidden, filial.ErrorType);
    }

    // ---- Minor 2: el daño visto al recoger llega a la recepción -----------------------------------

    [Fact]
    public async Task ListaDeEquipos_MarcaElDanadoAlRecoger()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var equipos = await EquiposAsync(db, envio);
        var request = new RecogerRequest
        {
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos =
                    [
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota" },
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                    ]
                }
            ]
        };
        Assert.True((await Tramite(db).RecogerAsync(request, Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await EquiposService(db).ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple());

        Assert.True(r.IsSuccess, r.Error);
        var danado = r.Value!.Items.Single(x => x.EnvioEquipoId == equipos[0]);
        Assert.True(danado.ReportadoDanado);
        Assert.False(danado.ReportadoFaltante);
        Assert.False(r.Value.Items.Single(x => x.EnvioEquipoId == equipos[1]).ReportadoDanado);
    }

    [Fact]
    public async Task ListarEquipos_IncompletoAlRecoger_TraeQueLeFalta()
    {
        // Tecnología lo recibe sabiendo qué le falta, sin darlo por faltante: el equipo sí viajó.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var equipos = await EquiposAsync(db, envio);
        var request = new RecogerRequest
        {
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos =
                    [
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Incompleto, Comentario = "Falta la fuente" },
                        new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                    ]
                }
            ]
        };
        Assert.True((await Tramite(db).RecogerAsync(request, Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await EquiposService(db).ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple());

        Assert.True(r.IsSuccess, r.Error);
        var incompleto = r.Value!.Items.Single(x => x.EnvioEquipoId == equipos[0]);
        Assert.Equal("Incompleto al recoger en Transportación: Falta la fuente", incompleto.DetalleIncompleto);
        Assert.False(incompleto.ReportadoFaltante);
        Assert.False(incompleto.ReportadoDanado);
        Assert.Null(r.Value.Items.Single(x => x.EnvioEquipoId == equipos[1]).DetalleIncompleto);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private static async Task<RecogerRequest> TodoFaltaAsync(SistemaEnviosDbContext db, Envio envio) => new()
    {
        Envios =
        [
            new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. (await EquiposAsync(db, envio)).Select(x => new EquipoRecogidoRequest
                    { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No está" })]
            }
        ]
    };

    private static async Task<RecogerRequest> TodoRecibidoAsync(SistemaEnviosDbContext db, Envio envio) => new()
    {
        Envios =
        [
            new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. (await EquiposAsync(db, envio)).Select(x => new EquipoRecogidoRequest
                    { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            }
        ]
    };

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(SistemaEnviosDbContext db, IUserContext u)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static void Perfil(SistemaEnviosDbContext db, string posicion, PerfilAlcance perfil)
    {
        if (db.PerfilesPorPosicion.Any(x => x.Posicion == posicion)) return;
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = posicion, Perfil = (byte)perfil });
        db.SaveChanges();
    }

    private static IUserContext TramiteUsuario(SistemaEnviosDbContext db)
    {
        Perfil(db, RolTramite, PerfilAlcance.TramiteArchivo);
        return FakeUserContext.ConRoles(EscenarioCustodia.UsuarioTramite, "Auxiliar de Archivo", EscenarioCustodia.FilialExternaId, RolTramite);
    }

    private static IUserContext TecnologiaUsuario(SistemaEnviosDbContext db)
    {
        Perfil(db, RolTecnologia, PerfilAlcance.Tecnologia);
        return FakeUserContext.ConRoles(UsuarioTecnologia, RolTecnologia, 1, RolTecnologia);
    }

    private static TramiteService Tramite(SistemaEnviosDbContext db, TimeProvider? reloj = null, string rol = RolTramite)
    {
        Perfil(db, RolTramite, PerfilAlcance.TramiteArchivo);
        var contexto = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, Ana, [rol]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(Guid.NewGuid());
        return new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        var u = TecnologiaUsuario(db);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }

    private static EnvioEquipoService EquiposService(SistemaEnviosDbContext db)
    {
        var u = TecnologiaUsuario(db);
        return new EnvioEquipoService(
            new EnvioEquipoRepository(db), new UnitOfWork(db),
            new AgregarEquipoEnvioRequestValidator(), new ActualizarEnvioEquipoRequestValidator(),
            db, u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)),
            ValidadorTicketDePrueba.QueAcepta());
    }
}
