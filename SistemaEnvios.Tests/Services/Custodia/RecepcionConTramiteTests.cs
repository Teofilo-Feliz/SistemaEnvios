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
/// La recepción de Tecnología con Trámite y Archivo de por medio: lo que Trámite entregó
/// (ENTREGADO_TECNOLOGIA) o trajo sin marcar la entrega (RECIBIDO_TRAMITE_ARCHIVO) solo se recibe
/// por «Recibir de Trámite»; la recepción individual y el lote lo rechazan, también si quedó una
/// recepción abierta de antes. Si Trámite no pudo ir, Tecnología recibe desde Transportación solo
/// con motivo, y Trámite deja de poder recogerlo. Recibir cierra el traslado.
/// </summary>
public sealed class RecepcionConTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string RolTecnologia = "Soporte Técnico";
    private const string Ana = "Ana Mercedes Peña";
    private const string Luis = "Luis Almonte";
    private const string SinTramite = "Este envío no lo ha recogido Trámite y Archivo. Indica el motivo para recibirlo directamente desde Transportación.";
    private const string DeTramite = "Este envío lo entregó Trámite y Archivo: recíbelo en «Recibir de Trámite».";
    private static readonly Guid UsuarioTecnologia = Guid.Parse("7ec07ec0-0000-4000-8000-000000000010");
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);
    private static readonly DatosDispositivo Pc = new("10.0.0.8", "Firefox", null, null);

    [Fact]
    public async Task Crear_EntregadoTecnologia_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);
        var eventosAntes = await db.EventosCustodia.CountAsync();

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(DeTramite, r.Error);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Recepciones.ToListAsync());
        Assert.Equal(eventosAntes, await db.EventosCustodia.CountAsync());
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        // Sigue por confirmar: la entrega de Trámite no se toca.
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Null(traslado.EntregadoPorUsuarioId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Trámite no vino hoy")]
    public async Task Crear_RecibidoTramite_Conflict(string? motivo)
    {
        // Ni el motivo del respaldo abre la puerta: lo que lleva Trámite se recibe por la vía nueva.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);
        var eventosAntes = await db.EventosCustodia.CountAsync();

        var r = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId, MotivoSinTramite = motivo });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(DeTramite, r.Error);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Recepciones.ToListAsync());
        Assert.Equal(eventosAntes, await db.EventosCustodia.CountAsync());
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Null(traslado.FechaEntrega);
        Assert.Null(traslado.EntregadoPorUsuarioId);
    }

    /// <summary>
    /// Antes por la recepción individual (atajo de CrearAsync), ahora por «Recibir de Trámite» desde
    /// la PC: la entrega que Trámite no marcó queda a nombre de quien recibe, y no en el historial de
    /// quien recogió.
    /// </summary>
    [Fact]
    public async Task Recibir_DesdeRecibidoTramite_RegistraEntregaPorTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-4));
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);

        var antes = DateTime.UtcNow;
        var r = await RecibirDeTramiteAsync(db, envio, conIncidencia: false);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.False(traslado.Activo);
        Assert.NotNull(traslado.FechaEntrega);
        Assert.True(traslado.FechaEntrega >= antes);
        Assert.Equal(RecepcionTramiteConsultaTests.UsuarioSoporte, traslado.EntregadoPorUsuarioId);
        Assert.Equal("Registrada por Tecnología al recibir.", traslado.MotivoEntregaEnNombre);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite);
        Assert.Equal(RecepcionTramiteConsultaTests.UsuarioSoporte, evento.UsuarioId);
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

    [Fact]
    public async Task Crear_RespaldoDesdeRecibidoTransportacion_SigueOk()
    {
        // Trámite no lo recogió: el respaldo con motivo sigue entero por la recepción individual.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var recepciones = Recepciones(db);

        var creada = await recepciones.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" });

        Assert.True(creada.IsSuccess, creada.Error);
        foreach (var linea in await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync())
        {
            var v = await recepciones.VerificarEquipoAsync(new VerificarEquipoRequest
            { RecepcionId = creada.Value, EnvioEquipoId = linea, Estado = EstadoRecepcionEquipoEnum.Verificado });
            Assert.True(v.IsSuccess, v.Error);
        }
        var completada = await recepciones.CompletarAsync(creada.Value);
        Assert.True(completada.IsSuccess, completada.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionSinTramite).ToListAsync());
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verificar_RecepcionAbiertaDeTramite_Conflict(bool entregado)
    {
        // Recepción abierta antes del despliegue: solo se continúa por «Recibir de Trámite».
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        if (entregado) await EntregarAsync(db, envio);
        var recepcionId = await RecepcionAbiertaAsync(db, envio, verificados: 0);
        var linea = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await Recepciones(db).VerificarEquipoAsync(new VerificarEquipoRequest
        { RecepcionId = recepcionId, EnvioEquipoId = linea, Estado = EstadoRecepcionEquipoEnum.Verificado });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(DeTramite, r.Error);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.RecepcionEquipos.ToListAsync());
        Assert.Equal(EstadoRecepcionEnum.Pendiente, (await db.Recepciones.SingleAsync()).EstadoRecepcion);
    }

    [Fact]
    public async Task Completar_RecepcionAbiertaDeTramite_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);
        // Todo verificado antes del despliegue: solo faltaba completarla.
        var recepcionId = await RecepcionAbiertaAsync(db, envio, verificados: 2);

        var r = await Recepciones(db).CompletarAsync(recepcionId);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(DeTramite, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoRecepcionEnum.EnProceso, (await db.Recepciones.SingleAsync()).EstadoRecepcion);
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.True((await db.TrasladosTramite.SingleAsync()).Activo);
    }

    [Fact]
    public async Task AsignarTecnico_EnvioDeTramite_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);
        var recepcionId = await RecepcionAbiertaAsync(db, envio, verificados: 0);
        var tecnico = Guid.NewGuid();
        db.UsuariosReferencia.Add(new UsuarioReferencia
        {
            UsuarioExternoId = tecnico, NombreCompleto = "Técnico", EsTecnico = true, Activo = true,
            FechaUltimaSincronizacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Recepciones(db).AsignarTecnicoAsync(new AsignarTecnicoRequest { RecepcionId = recepcionId, TecnicoAsignadoUsuarioId = tecnico });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(DeTramite, r.Error);
        db.ChangeTracker.Clear();
        var recepcion = await db.Recepciones.SingleAsync();
        Assert.Null(recepcion.TecnicoAsignadoUsuarioId);
        Assert.Equal(EstadoRecepcionEnum.Pendiente, recepcion.EstadoRecepcion);
    }

    [Fact]
    public async Task RecibirLote_OmiteEnviosDeTramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregado = await e.EnvioEnTransportacionAsync(1);
        var sinMarcar = await e.EnvioEnTransportacionAsync(1);
        // El respaldo ya abierto con su motivo sí entra: el lote lo termina.
        var respaldo = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), entregado, sinMarcar);
        await EntregarAsync(db, entregado);
        // Una recepción abierta antes del despliegue tampoco lo deja entrar al lote.
        await RecepcionAbiertaAsync(db, entregado, verificados: 1);
        Assert.True((await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = respaldo.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Recepciones(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [entregado.EnvioId, sinMarcar.EnvioId, respaldo.EnvioId] });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([respaldo.EnvioId], r.Value!.Recibidos);
        Assert.Equal(
            [(entregado.EnvioId, entregado.NumeroEnvio, DeTramite), (sinMarcar.EnvioId, sinMarcar.NumeroEnvio, DeTramite)],
            r.Value.Omitidos.Select(x => (x.EnvioId, x.NumeroEnvio, x.Motivo)));
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(entregado)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(sinMarcar)).EstadoEnvio.Codigo);
        Assert.False(await db.Recepciones.AnyAsync(x => x.EnvioId == sinMarcar.EnvioId));
        Assert.All(await db.TrasladosTramite.ToListAsync(), x => Assert.True(x.Activo));
    }

    [Fact]
    public async Task Completar_CierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);

        var r = await RecibirDeTramiteAsync(db, envio, conIncidencia: false);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.False(traslado.Activo);
        Assert.NotNull(traslado.FechaEntrega);
        // La entrega fue de Trámite: recibirla no la reescribe.
        Assert.Null(traslado.EntregadoPorUsuarioId);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
    }

    [Fact]
    public async Task Completar_ConIncidencia_CierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, envio);

        var r = await RecibirDeTramiteAsync(db, envio, conIncidencia: true);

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

        var r = await RecibirDeTramiteAsync(db, envio, conIncidencia: false);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.False(traslado.Activo);
        Assert.Equal(RecepcionTramiteConsultaTests.UsuarioSoporte, traslado.EntregadoPorUsuarioId);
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

    /// <summary>
    /// Recibe por «Recibir de Trámite» desde la PC (sirve para lo entregado y para lo que Trámite
    /// trajo sin marcar), el primer equipo dañado si se pide.
    /// </summary>
    private static async Task<Result<RecibirDeTramiteResponse>> RecibirDeTramiteAsync(SistemaEnviosDbContext db, Envio envio, bool conIncidencia)
    {
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        var pedido = new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.SinQr,
            Motivo = "Recibido desde la PC.",
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [.. lineas.Select((x, i) => conIncidencia && i == 0
                        ? new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota." }
                        : new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                }
            ]
        };
        return await RecepcionTramiteConsultaTests.Servicio(db).RecibirAsync(pedido, Pc);
    }

    /// <summary>
    /// Una recepción que quedó abierta antes del despliegue (por la recepción individual), con los
    /// primeros <paramref name="verificados"/> equipos ya verificados.
    /// </summary>
    private static async Task<int> RecepcionAbiertaAsync(SistemaEnviosDbContext db, Envio envio, int verificados)
    {
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        var recepcion = new Recepcion
        {
            EnvioId = envio.EnvioId,
            UsuarioQueAsignoId = UsuarioTecnologia,
            EstadoRecepcion = verificados > 0 ? EstadoRecepcionEnum.EnProceso : EstadoRecepcionEnum.Pendiente,
            Equipos = [.. lineas.Take(verificados).Select(x => new RecepcionEquipo
            {
                EnvioEquipoId = x, EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Verificado, FechaVerificacion = DateTime.UtcNow
            })]
        };
        db.Recepciones.Add(recepcion);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return recepcion.RecepcionId;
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
