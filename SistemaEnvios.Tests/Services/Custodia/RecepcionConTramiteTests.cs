using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La recepción de Tecnología con Trámite y Archivo de por medio: lo normal es recibir lo que
/// Trámite entregó (ENTREGADO_TECNOLOGIA); si Trámite dejó los equipos sin marcar la entrega,
/// Tecnología recibe desde RECIBIDO_TRAMITE_ARCHIVO y la entrega queda anotada a su nombre; si
/// Trámite no pudo ir, recibe desde Transportación solo con motivo, y Trámite deja de poder
/// recogerlo. Completar la recepción cierra el traslado.
/// </summary>
public sealed class RecepcionConTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string RolTecnologia = "Soporte Técnico";
    private const string Ana = "Ana Mercedes Peña";
    private const string Luis = "Luis Almonte";
    private const string SinTramite = "Este envío no lo ha recogido Trámite y Archivo. Indica el motivo para recibirlo directamente desde Transportación.";
    private static readonly Guid UsuarioTecnologia = Guid.Parse("7ec07ec0-0000-4000-8000-000000000010");
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Crear_DesdeEntregadoTecnologia_SinMotivo_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);
        var avisosAntes = await db.Notificaciones.CountAsync();

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(envio.EnvioId, (await db.Recepciones.SingleAsync()).EnvioId);
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionSinTramite).ToListAsync());
        Assert.Equal(avisosAntes, await db.Notificaciones.CountAsync());
        // La entrega fue de Trámite: la recepción no la reescribe.
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.Null(traslado.EntregadoPorUsuarioId);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
    }

    [Fact]
    public async Task Crear_DesdeRecibidoTramite_RegistraEntregaPorTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-4));
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);

        var antes = DateTime.UtcNow;
        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        // El envío no cambia de estado: Tecnología lo verifica desde aquí.
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.NotNull(traslado.FechaEntrega);
        Assert.True(traslado.FechaEntrega >= antes);
        Assert.Equal(UsuarioTecnologia, traslado.EntregadoPorUsuarioId);
        Assert.Equal("Registrada por Tecnología al recibir.", traslado.MotivoEntregaEnNombre);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite);
        Assert.Equal(UsuarioTecnologia, evento.UsuarioId);
        Assert.Equal("Registrada por Tecnología al recibir.", evento.Observaciones);
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionSinTramite).ToListAsync());

        // Luis no entregó: su historial solo muestra la recogida, y ya no lo lleva encima.
        var historial = await Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis).ObtenerHistorialAsync(hoy, hoy);
        Assert.True(historial.IsSuccess, historial.Error);
        Assert.Equal([(envio.NumeroEnvio, TramiteService.AccionRecogido)],
            historial.Value!.Dias.SelectMany(x => x.Movimientos).Select(x => (x.NumeroEnvio, x.Accion)));
        var pendientes = await Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis).ObtenerPendientesAsync();
        Assert.Empty(pendientes.Value!.LlevoEncima);
        var entrega = await Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis)
            .EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.Equal(ErrorType.Conflict, entrega.ErrorType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public async Task Crear_DesdeTransportacionSinMotivo_Falla(string? motivo)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId, MotivoSinTramite = motivo });

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(SinTramite, r.Error);
        await NadaRegistradoAsync(db);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("  ab  ")]
    public async Task Crear_DesdeTransportacionMotivoCorto_Falla(string motivo)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId, MotivoSinTramite = motivo });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        await NadaRegistradoAsync(db);
    }

    [Fact]
    public async Task Crear_MotivoDeMasDe500_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId, MotivoSinTramite = new string('x', 501) });
        var recortado = await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "  " + new string('x', 500) + "  " });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        // Se cuenta ya recortado.
        Assert.True(recortado.IsSuccess, recortado.Error);
    }

    [Fact]
    public async Task Crear_DesdeTransportacionConMotivo_RegistraEventoYAvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "  Trámite no vino hoy  " });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Single(await db.Recepciones.ToListAsync());
        var evento = await db.EventosCustodia.SingleAsync();
        Assert.Equal(TiposEventoCustodia.RecepcionSinTramite, evento.Tipo);
        Assert.Equal(envio.EnvioId, evento.EnvioId);
        Assert.Equal(UsuarioTecnologia, evento.UsuarioId);
        Assert.Equal("Trámite no vino hoy", evento.Observaciones);
        var aviso = await db.Notificaciones.SingleAsync();
        Assert.Equal(AvisosDeCustodia.TipoRecepcionSinTramite, aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.DestinoTramite, aviso.DestinatarioRol);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal("Tecnología recibió sin Trámite", aviso.Titulo);
        Assert.Equal($"Tecnología está recibiendo el envío {envio.NumeroEnvio} directamente desde Transportación. Motivo: Trámite no vino hoy", aviso.Mensaje);
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
    }

    [Fact]
    public async Task Recoger_ConRecepcionAbierta_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var otro = await e.EnvioEnTransportacionAsync(1);
        var envio = await e.EnvioEnTransportacionAsync(2);
        Assert.True((await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Tramite(db).RecogerAsync(await RecogidaAsync(db, otro, envio), Telefono);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede recogerse: Tecnología ya lo está recibiendo.", r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(otro)).EstadoEnvio.Codigo);
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecogidaTramite).ToListAsync());
    }

    [Fact]
    public async Task Pendientes_NoMuestraEnvioConRecepcionAbierta()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var otro = await e.EnvioEnTransportacionAsync(1);
        var envio = await e.EnvioEnTransportacionAsync(2);
        Assert.True((await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Tramite(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([otro.EnvioId], r.Value!.PorRecoger.Select(x => x.EnvioId));
    }

    [Fact]
    public async Task Verificar_EnEntregadoTecnologia_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);
        var recepciones = Recepciones(db);
        var recepcion = await recepciones.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        var linea = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await recepciones.VerificarEquipoAsync(new VerificarEquipoRequest
        { RecepcionId = recepcion.Value, EnvioEquipoId = linea, Estado = EstadoRecepcionEquipoEnum.Verificado });

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Verificar_EnRecibidoTramite_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var recepciones = Recepciones(db);
        var recepcion = await recepciones.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        var linea = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await recepciones.VerificarEquipoAsync(new VerificarEquipoRequest
        { RecepcionId = recepcion.Value, EnvioEquipoId = linea, Estado = EstadoRecepcionEquipoEnum.Verificado });

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Completar_CierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);

        var r = await RecibirAsync(db, envio, conIncidencia: false);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.False(traslado.Activo);
        Assert.NotNull(traslado.FechaEntrega);
    }

    [Fact]
    public async Task Completar_ConIncidencia_CierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);

        var r = await RecibirAsync(db, envio, conIncidencia: true);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.False((await db.TrasladosTramite.SingleAsync()).Activo);
    }

    [Fact]
    public async Task Completar_DesdeRecibidoTramite_CierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);

        var r = await RecibirAsync(db, envio, conIncidencia: false);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.False(traslado.Activo);
        Assert.Equal(UsuarioTecnologia, traslado.EntregadoPorUsuarioId);
    }

    [Fact]
    public async Task Crear_Privado_SinCambios()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, privado: true, equipos: 1);

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Single(await db.Recepciones.ToListAsync());
        Assert.Empty(await db.EventosCustodia.ToListAsync());
        Assert.Empty(await db.Notificaciones.ToListAsync());
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
    }

    [Fact]
    public async Task DetalleEnvio_EnTramite_DevuelveResponsable()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);

        var recogido = await DevolucionPorChoferTests.Envios(db).ObtenerAsync(envio.EnvioId);
        Assert.True(recogido.IsSuccess, recogido.Error);
        Assert.Equal(Luis, recogido.Value!.ResponsableTramite);

        // Entregado a Tecnología: Trámite lo sigue teniendo hasta que Tecnología lo recibe.
        var otro = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), otro);
        await EntregarAsync(db, otro);
        var entregado = await DevolucionPorChoferTests.Envios(db).ObtenerAsync(otro.EnvioId);
        Assert.True(entregado.IsSuccess, entregado.Error);
        Assert.Equal(Ana, entregado.Value!.ResponsableTramite);
    }

    [Fact]
    public async Task DetalleEnvio_FueraDeTramite_SinResponsable()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);

        var r = await DevolucionPorChoferTests.Envios(db).ObtenerAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Null(r.Value!.ResponsableTramite);
    }

    private static async Task NadaRegistradoAsync(SistemaEnviosDbContext db)
    {
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Recepciones.ToListAsync());
        Assert.Empty(await db.EventosCustodia.ToListAsync());
        Assert.Empty(await db.Notificaciones.ToListAsync());
    }

    /// <summary>Crea la recepción, verifica cada equipo (el primero con incidencia si se pide) y la completa.</summary>
    private static async Task<Result> RecibirAsync(SistemaEnviosDbContext db, Envio envio, bool conIncidencia)
    {
        var recepciones = Recepciones(db);
        var creada = await recepciones.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        Assert.True(creada.IsSuccess, creada.Error);
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        for (var i = 0; i < lineas.Count; i++)
        {
            var incidencia = conIncidencia && i == 0;
            var v = await recepciones.VerificarEquipoAsync(new VerificarEquipoRequest
            {
                RecepcionId = creada.Value, EnvioEquipoId = lineas[i],
                Estado = incidencia ? EstadoRecepcionEquipoEnum.VerificadoConIncidencia : EstadoRecepcionEquipoEnum.Verificado,
                Observaciones = incidencia ? "Pantalla rota." : null
            });
            Assert.True(v.IsSuccess, v.Error);
        }
        return await recepciones.CompletarAsync(creada.Value);
    }

    private static async Task<RecogerRequest> RecogidaAsync(SistemaEnviosDbContext db, params Envio[] envios)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
        {
            var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        }
        return new RecogerRequest { Envios = lista };
    }

    private static async Task RecogerAsync(SistemaEnviosDbContext db, TramiteService servicio, params Envio[] envios)
    {
        var r = await servicio.RecogerAsync(await RecogidaAsync(db, envios), Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    /// <summary>Lo entrega quien lo recogió (Ana, en estas pruebas).</summary>
    private static async Task EntregarAsync(SistemaEnviosDbContext db, Envio envio)
    {
        var r = await Tramite(db).EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static TramiteService Tramite(SistemaEnviosDbContext db, Guid? usuario = null, string nombre = Ana)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(usuario ?? EscenarioCustodia.UsuarioTramite, nombre, [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator());
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTecnologia))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTecnologia, Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        IUserContext u = FakeUserContext.ConRoles(UsuarioTecnologia, RolTecnologia, 1, RolTecnologia);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }
}
