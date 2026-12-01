using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Transportación confirma con su propia sesión lo que el chofer dejó en la sede, verificando
/// equipo por equipo: leyendo su QR, desde la bandeja o, si el chofer no pudo marcarlo, en su
/// nombre con motivo. Recién ahí el envío queda en RECIBIDO_TRANSPORTACION y se cierra el tramo.
/// </summary>
public sealed class RecepcionSedeConfirmarTests
{
    internal static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000e1");
    private const string RolTransportacion = "Encargado Transportación";
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);
    private static readonly DatosDispositivo Oficina = new("10.0.0.7", "Firefox", null, null);
    private static readonly DateTime Inicio = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Recibir_Bandeja_PasaARecibidoYCierraAsignacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await EnCaminoAsync(e), await EnCaminoAsync(e) };
        await EntregarAsync(db, reloj, envios);
        reloj.Avanzar(TimeSpan.FromMinutes(15));

        var r = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envios), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value!.Recibidos);
        db.ChangeTracker.Clear();
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var asignaciones = await db.AsignacionesChofer.ToListAsync();
        Assert.All(asignaciones, a =>
        {
            Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, a.Resultado);
            Assert.False(a.Activa);
            Assert.Equal(Inicio.AddMinutes(15), a.FechaFin);
            // Cuándo lo dejó el chofer no cambia: lo dijo él al pulsar.
            Assert.Equal(Inicio, a.FechaEntregaDestino);
        });
        var historial = await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envios[0].EnvioId)
            .OrderByDescending(x => x.HistorialEstadoEnvioId).FirstAsync();
        Assert.Equal("Recibido en Transportación por Carmen Rosario (desde la bandeja).", historial.Observaciones);
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    [Fact]
    public async Task Recibir_Bandeja_AvisaATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = Assert.Single(await db.Notificaciones.ToListAsync());
        Assert.Equal((AvisosDeCustodia.TipoDisponibleParaTramite, AvisosDeCustodia.DestinoTramite), (aviso.Tipo, aviso.DestinatarioRol));
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
    }

    [Fact]
    public async Task Recibir_Qr_TokenVigente_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        reloj.Avanzar(TimeSpan.FromHours(23));

        var r = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: lote.Token), Flota);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion);
        Assert.Equal("Recibido en Transportación por Carmen Rosario (con QR).", evento.Observaciones);
        Assert.Equal((18.4861m, -69.9312m), (evento.Latitud!.Value, evento.Longitud!.Value));
    }

    [Fact]
    public async Task Recibir_Qr_TokenVencido_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        reloj.Avanzar(TimeSpan.FromHours(24));

        var r = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: lote.Token), Flota);
        // Vencido el QR, desde la bandeja sí se puede.
        var bandeja = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio), Oficina);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El código venció: recíbelo desde la bandeja.", r.Error);
        Assert.True(bandeja.IsSuccess, bandeja.Error);
    }

    [Fact]
    public async Task Recibir_Qr_TokenInexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        var otro = await EnCaminoAsync(e);
        var usado = await EntregarAsync(db, TimeProvider.System, otro);
        Assert.True((await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, otro, token: usado.Token), Flota)).IsSuccess);

        var inexistente = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: Guid.NewGuid()), Flota);
        var yaUsado = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: usado.Token), Flota);

        Assert.Equal((ErrorType.NotFound, "No hay una entrega pendiente con ese QR."), (inexistente.ErrorType, inexistente.Error));
        Assert.Equal((ErrorType.NotFound, "No hay una entrega pendiente con ese QR."), (yaUsado.ErrorType, yaUsado.Error));
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.NotEqual(Guid.Empty, lote.Token);
    }

    [Fact]
    public async Task Recibir_Qr_LoteYaConfirmadoPorOtro_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await EnCaminoAsync(e), await EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        var request = await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envios, token: lote.Token);
        IUserContext luis = new FakeUserContextConNombre(Guid.NewGuid(), "Luis Peña", [RolTransportacion]);
        Assert.True((await Servicio(db).RecibirAsync(request, Flota)).IsSuccess);

        var r = await Servicio(db, usuario: luis).RecibirAsync(request, Flota);

        Assert.Equal((ErrorType.Conflict, $"El envío {envios[0].NumeroEnvio} ya lo confirmó Carmen Rosario."), (r.ErrorType, r.Error));
        Assert.Equal(2, await db.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion));
    }

    [Fact]
    public async Task Recibir_Qr_EnvioDeOtroLote_Validation()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var delLote = await EnCaminoAsync(e);
        var deOtro = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, delLote);
        await EntregarAsync(db, TimeProvider.System, deOtro);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, [delLote, deOtro], token: lote.Token), Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal($"El envío {deOtro.NumeroEnvio} no es de la entrega de ese QR.", r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(delLote)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_EnNombreDelChofer_DesdeEnTransito_ConMotivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        // Justo el caso sin otra salida: el chofer no tiene usuario y está inactivo.
        e.Chofer.UsuarioId = null;
        e.Chofer.Activo = false;
        await db.SaveChangesAsync();

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, envio,
            motivo: "  El chofer no tiene usuario; los equipos llegaron con él.  "), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var a = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal((ResultadoAsignacionChoferEnum.Finalizada, false), (a.Resultado, a.Activa));
        Assert.NotNull(a.FechaEntregaDestino);
        Assert.Equal(a.FechaFin, a.FechaEntregaDestino);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion);
        Assert.Equal(UsuarioTransportacion, evento.UsuarioId);
        Assert.Equal(e.Chofer.ChoferInternoId, evento.ChoferInternoId);
        Assert.Equal("Recibido en Transportación por Carmen Rosario (en nombre del chofer Ramón Castillo: " +
            "El chofer no tiene usuario; los equipos llegaron con él.).", evento.Observaciones);
        Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite).ToListAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData(" ab ")]
    public async Task Recibir_EnNombreDelChofer_SinMotivo_Validation(string? motivo)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, envio, motivo: motivo), Oficina);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_EnNombreDelChofer_HaciaFilialOSinChofer_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var haciaFilial = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, haciaFilial, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await db.SaveChangesAsync();
        var sinChofer = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r1 = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, haciaFilial, motivo: "Sin batería."), Oficina);
        var r2 = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, sinChofer, motivo: "Sin batería."), Oficina);

        Assert.Equal(ErrorType.Conflict, r1.ErrorType);
        Assert.Equal(ErrorType.Conflict, r2.ErrorType);
        Assert.Equal($"El envío {sinChofer.NumeroEnvio} no puede recibirse: no está en tránsito hacia la sede con un chofer a cargo.", r2.Error);
    }

    [Fact]
    public async Task Recibir_Bandeja_EnvioEnTransito_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio), Oficina);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede recibirse: el chofer todavía no lo marcó como entregado " +
            "(recíbelo en nombre del chofer).", r.Error);
    }

    [Fact]
    public async Task Recibir_ConFaltaEIncompleto_CreaIncidenciasConChoferEnDescripcionYAviso()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 3);
        await EntregarAsync(db, TimeProvider.System, envio);
        var equipos = await EquiposAsync(db, envio);
        var request = Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos =
            [
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = " No venía en la caja. " },
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Incompleto, Comentario = "Sin cargador." },
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[2], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
            ]
        });

        var r = await Servicio(db).RecibirAsync(request, Oficina);

        Assert.True(r.IsSuccess, r.Error);
        var incidencias = await db.Incidencias.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.Equal((equipos[0], TiposIncidencia.Faltante), (incidencias[0].EnvioEquipoId!.Value, incidencias[0].Tipo));
        Assert.Equal("Falta al recibir en Transportación del chofer Ramón Castillo: No venía en la caja.", incidencias[0].Descripcion);
        Assert.Equal((equipos[1], TiposIncidencia.Incompleto), (incidencias[1].EnvioEquipoId!.Value, incidencias[1].Tipo));
        Assert.Equal("Incompleto al recibir en Transportación del chofer Ramón Castillo: Sin cargador.", incidencias[1].Descripcion);
        // Del equipo y no del tramo (CK_Incidencias_UnSoloAlcance): el tramo del chofer lo dice la
        // descripción y el evento, que lleva su asignación.
        Assert.All(incidencias, x => Assert.Null(x.TransporteId));
        Assert.All(incidencias, x => Assert.Equal(UsuarioTransportacion, x.UsuarioCreacionId));
        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionSede);
        Assert.Equal("SEDE_PROBLEMA_EN_RECEPCION", aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.DestinoTransportacion, aviso.DestinatarioRol);
        Assert.Equal("Equipos con problema al recibir del chofer", aviso.Titulo);
        Assert.Equal($"Transportación recibió el envío {envio.NumeroEnvio} del chofer Ramón Castillo. " +
            "Equipos con problema: 1 faltante y 1 incompleto.", aviso.Mensaje);
        // El envío sigue: lo que llegó lo recoge Trámite.
        Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite).ToListAsync());
    }

    /// <summary>
    /// Un faltante no detiene el envío, aunque falten todos: Trámite lo ve con sus faltantes, lo
    /// recoge sin equipos que verificar, y nadie le pide a Tecnología recibirlo por respaldo.
    /// </summary>
    [Fact]
    public async Task Recibir_TodosFaltan_TramiteLoRecogeIgual()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);
        var equipos = await EquiposAsync(db, envio);
        var request = Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No llegó." })]
        });

        var r = await Servicio(db).RecibirAsync(request, Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal($"Transportación recibió el envío {envio.NumeroEnvio} del chofer Ramón Castillo. Equipos con problema: 2 faltantes.",
            (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionSede)).Mensaje);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSinEquiposParaRecoger));

        var tramite = await Tramite(db).ObtenerPendientesAsync();
        Assert.True(tramite.IsSuccess, tramite.Error);
        var porRecoger = Assert.Single(tramite.Value!.PorRecoger);
        Assert.Empty(porRecoger.Equipos);
        Assert.Equal(2, porRecoger.EquiposFaltantes);

        var recogida = await Tramite(db).RecogerAsync(new RecogerRequest
        { Envios = [new RecogerEnvioRequest { EnvioId = envio.EnvioId, Equipos = [] }] }, Oficina);

        Assert.True(recogida.IsSuccess, recogida.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    /// <summary>
    /// ENV-2026-12-002057 en QA: su único equipo faltó al recibir en la sede y el envío se quedaba
    /// en Transportación. Ahora recorre el flujo completo y Tecnología lo cierra con incidencia.
    /// </summary>
    [Fact]
    public async Task Recibir_UnicoEquipoFalta_SigueHastaTecnologiaConIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 1);
        await EntregarAsync(db, TimeProvider.System, envio);
        var linea = Assert.Single(await EquiposAsync(db, envio));
        var enSede = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = linea, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "Falta prueba" }]
        }), Oficina);
        Assert.True(enSede.IsSuccess, enSede.Error);
        db.ChangeTracker.Clear();

        var recogida = await Tramite(db).RecogerAsync(new RecogerRequest
        { Envios = [new RecogerEnvioRequest { EnvioId = envio.EnvioId, Equipos = [] }] }, Oficina);
        Assert.True(recogida.IsSuccess, recogida.Error);
        db.ChangeTracker.Clear();
        var entrega = await Tramite(db).EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Oficina);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();

        var recepciones = RecepcionesTecnologia(db);
        var creada = await recepciones.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        Assert.True(creada.IsSuccess, creada.Error);
        var verificada = await recepciones.VerificarEquipoAsync(new VerificarEquipoRequest
        {
            RecepcionId = creada.Value, EnvioEquipoId = linea,
            Estado = EstadoRecepcionEquipoEnum.VerificadoConIncidencia, Observaciones = "No llegó: se reportó como faltante en el camino."
        });
        Assert.True(verificada.IsSuccess, verificada.Error);
        var completada = await recepciones.CompletarAsync(creada.Value);
        Assert.True(completada.IsSuccess, completada.Error);

        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        // El historial conserva que faltó al recibirlo en la sede.
        Assert.Equal(TiposIncidencia.Faltante, (await db.Incidencias.SingleAsync(x => x.EnvioEquipoId == linea)).Tipo);
    }

    private static RecepcionService RecepcionesTecnologia(SistemaEnviosDbContext db)
    {
        const string RolTecnologia = "Soporte Técnico";
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTecnologia))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTecnologia, Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        IUserContext u = FakeUserContext.ConRoles(Guid.Parse("7ec07ec0-0000-4000-8000-000000000010"), RolTecnologia, 1, RolTecnologia);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }

    /// <summary>
    /// Lo que Transportación marcó "Falta" al recibir del chofer no lo tiene nadie: Trámite no lo ve
    /// ni se le pide, para que la pérdida no se cargue al tramo Transportación → Trámite.
    /// </summary>
    [Fact]
    public async Task Recoger_EquipoYaFaltanteEnSede_NoSePideNiSeLista()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var equipos = await ConfirmarConUnaFaltaAsync(db, envio);

        var pendientes = await Tramite(db).ObtenerPendientesAsync();
        var conElFaltante = await Tramite(db).RecogerAsync(Recogida(envio, equipos), Oficina);
        var soloElQueEsta = await Tramite(db).RecogerAsync(Recogida(envio, equipos[1]), Oficina);
        var llevoEncima = await Tramite(db).ObtenerPendientesAsync();

        Assert.True(pendientes.IsSuccess, pendientes.Error);
        var porRecoger = Assert.Single(pendientes.Value!.PorRecoger);
        Assert.Equal(1, porRecoger.EquiposFaltantes);
        Assert.Equal([equipos[1]], porRecoger.Equipos.Select(x => x.EnvioEquipoId));
        Assert.Equal((ErrorType.Validation, $"El envío {envio.NumeroEnvio} no puede recogerse: los equipos indicados no son los del envío."),
            (conElFaltante.ErrorType, conElFaltante.Error));
        Assert.True(soloElQueEsta.IsSuccess, soloElQueEsta.Error);
        Assert.Equal([equipos[1]], Assert.Single(llevoEncima.Value!.LlevoEncima).Equipos.Select(x => x.EnvioEquipoId));
    }

    [Fact]
    public async Task Recoger_NoDuplicaIncidenciaFaltante()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var equipos = await ConfirmarConUnaFaltaAsync(db, envio);

        var r = await Tramite(db).RecogerAsync(Recogida(envio, equipos[1]), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var faltante = Assert.Single(await db.Incidencias.Where(x => x.EnvioEquipoId == equipos[0]).ToListAsync());
        Assert.StartsWith("Falta al recibir en Transportación del chofer Ramón Castillo", faltante.Descripcion);
        Assert.Equal(1, await db.Incidencias.CountAsync());
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.FaltanteEnRecogida));
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoFaltanteEnRecogida));
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    /// <summary>Ramón entrega y Transportación confirma con el primer equipo en Falta y el segundo recibido.</summary>
    private static async Task<List<int>> ConfirmarConUnaFaltaAsync(SistemaEnviosDbContext db, Envio envio)
    {
        await EntregarAsync(db, TimeProvider.System, envio);
        var equipos = await EquiposAsync(db, envio);
        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos =
            [
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía." },
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
            ]
        }), Oficina);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        return equipos;
    }

    private static RecogerRequest Recogida(Envio envio, params IEnumerable<int> equipos) => new()
    {
        Envios =
        [
            new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            }
        ]
    };

    [Fact]
    public async Task Recibir_ConfirmaElPropioChofer_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        // Ramón también es de Transportación: no puede confirmar lo que él mismo entregó.
        IUserContext ramon = new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", [RolTransportacion]);

        var bandeja = await Servicio(db, usuario: ramon).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio), Oficina);
        var qr = await Servicio(db, usuario: ramon).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: lote.Token), Oficina);

        Assert.Equal(ErrorType.Forbidden, bandeja.ErrorType);
        Assert.Equal("No puedes confirmar una entrega tuya.", bandeja.Error);
        Assert.Equal(ErrorType.Forbidden, qr.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    // Solo para probar con un único usuario chofer: appsettings.Development.json lo enciende.
    [Fact]
    public async Task Recibir_ConfirmaElPropioChofer_ConPermisoDePruebas_Confirma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        IUserContext ramon = new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", [RolTransportacion]);

        var r = await Servicio(db, usuario: ramon, permitirEntregaPropia: true)
            .RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: lote.Token), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_PerfilFilial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Servicio(db, usuario: FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial"))
            .RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio), Oficina);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("Solo Transportación puede recibir lo que entrega el chofer en la sede.", r.Error);
    }

    [Fact]
    public async Task Recibir_FaltaUnEquipoPorInformar_Validation()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 3);
        await EntregarAsync(db, TimeProvider.System, envio);
        var equipos = await EquiposAsync(db, envio);
        var request = Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [.. equipos.Take(2).Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
        });

        var r = await Servicio(db).RecibirAsync(request, Oficina);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede recibirse: faltan equipos por verificar.", r.Error);
    }

    /// <summary>
    /// Lo que ya quedó como faltante en un tramo anterior no lo tiene nadie: no se pide ni se acepta.
    /// </summary>
    [Fact]
    public async Task Recibir_EquipoYaFaltante_NoSePideNiSeAcepta()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 3);
        var equipos = await EquiposAsync(db, envio);
        db.Incidencias.Add(new Incidencia
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = equipos[0], Tipo = TiposIncidencia.Faltante,
            Descripcion = "Faltante detectado en el cambio de chofer.", FechaCreacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await EntregarAsync(db, TimeProvider.System, envio);
        RecibirEnSedeRequest Con(IEnumerable<int> ids) => Pedido(ViaRecepcionSedeEnum.Bandeja, null, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [.. ids.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
        });

        var conTodos = await Servicio(db).RecibirAsync(Con(equipos), Oficina);
        var sinElFaltante = await Servicio(db).RecibirAsync(Con(equipos.Skip(1)), Oficina);

        Assert.Equal(ErrorType.Validation, conTodos.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede recibirse: los equipos indicados no son los del envío.", conTodos.Error);
        Assert.True(sinElFaltante.IsSuccess, sinElFaltante.Error);
    }

    [Fact]
    public async Task Recibir_LoteConUnoInvalido_NoGuardaNinguno()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bueno = await EnCaminoAsync(e);
        var enCamino = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, bueno);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [bueno, enCamino]), Oficina);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains(enCamino.NumeroEnvio, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(bueno)).EstadoEnvio.Codigo);
        Assert.True((await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == bueno.EnvioId)).Activa);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion));
        Assert.Empty(await db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task Recibir_LimpiaTokenYCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envio, token: lote.Token), Flota);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var a = await db.AsignacionesChofer.SingleAsync();
        Assert.Null(a.TokenEntregaSede);
        Assert.Null(a.CodigoEntregaSede);
        Assert.Null(a.FechaCodigoEntregaSede);
        Assert.Equal(ErrorType.NotFound, (await Servicio(db).ObtenerLotePorTokenAsync(lote.Token)).ErrorType);
    }

    [Theory]
    [InlineData(ViaRecepcionSedeEnum.Qr, "Recibido en Transportación por Carmen Rosario (con QR).")]
    [InlineData(ViaRecepcionSedeEnum.Bandeja, "Recibido en Transportación por Carmen Rosario (desde la bandeja).")]
    [InlineData(ViaRecepcionSedeEnum.EnNombreDelChofer, "Recibido en Transportación por Carmen Rosario (en nombre del chofer Ramón Castillo: Sin batería.).")]
    public async Task Recibir_EventoRecepcionTransportacion_ConObservacionDeLaVia(ViaRecepcionSedeEnum via, string observacion)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        Guid? token = null;
        if (via != ViaRecepcionSedeEnum.EnNombreDelChofer)
            token = (await EntregarAsync(db, TimeProvider.System, envio)).Token;

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, via, envio,
            token: via == ViaRecepcionSedeEnum.Qr ? token : null,
            motivo: via == ViaRecepcionSedeEnum.EnNombreDelChofer ? "Sin batería." : null), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var a = await db.AsignacionesChofer.SingleAsync();
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion);
        Assert.Equal(UsuarioTransportacion, evento.UsuarioId);
        Assert.Equal(a.AsignacionChoferId, evento.AsignacionChoferId);
        Assert.Equal(e.Chofer.ChoferInternoId, evento.ChoferInternoId);
        Assert.Equal(("10.1.2.3", "Android"), (evento.Ip, evento.Dispositivo));
        Assert.Equal(observacion, evento.Observaciones);
        var historial = await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId)
            .OrderByDescending(x => x.HistorialEstadoEnvioId).FirstAsync();
        Assert.Equal(observacion, historial.Observaciones);
    }

    [Fact]
    public async Task Recibir_DosVeces_SegundaConflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);
        var request = await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, envio);
        IUserContext otro = new FakeUserContextConNombre(Guid.NewGuid(), "Luis Peña", [RolTransportacion]);

        var primera = await Servicio(db).RecibirAsync(request, Oficina);
        var segunda = await Servicio(db, usuario: otro).RecibirAsync(request, Oficina);

        Assert.True(primera.IsSuccess, primera.Error);
        Assert.Equal(ErrorType.Conflict, segunda.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} ya lo confirmó Carmen Rosario.", segunda.Error);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion).ToListAsync());
        Assert.Single(await db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task Recibir_EnvioRepetido_Validation()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [envio, envio]), Oficina);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>Envío en tránsito hacia la sede con la asignación de Ramón ya confirmada.</summary>
    internal static async Task<Envio> EnCaminoAsync(EscenarioCustodia e, int equipos = 2)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, equipos: equipos);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        a.FechaConfirmacion = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    /// <summary>Ramón pulsa "Entregué en la sede".</summary>
    private static async Task<EntregaSedeResponse> EntregarAsync(SistemaEnviosDbContext db, TimeProvider reloj, params Envio[] envios)
    {
        var r = await new ChoferService(db, new UnitOfWork(db), CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(db),
                new RegistroCustodia(db), reloj, new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Flota);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private static RecibirEnSedeRequest Pedido(ViaRecepcionSedeEnum via, Guid? token, string? motivo, params RecogerEnvioRequest[] envios) => new()
    {
        Envios = [.. envios], Via = via, Token = token, Motivo = motivo
    };

    private static Task<RecibirEnSedeRequest> TodoRecibidoAsync(
        SistemaEnviosDbContext db, ViaRecepcionSedeEnum via, Envio envio, Guid? token = null, string? motivo = null) =>
        TodoRecibidoAsync(db, via, [envio], token, motivo);

    /// <summary>Todos los equipos de cada envío, recibidos.</summary>
    internal static async Task<RecibirEnSedeRequest> TodoRecibidoAsync(
        SistemaEnviosDbContext db, ViaRecepcionSedeEnum via, Envio[] envios, Guid? token = null, string? motivo = null)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. (await EquiposAsync(db, envio)).Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        return Pedido(via, token, motivo, [.. lista]);
    }

    private static TramiteService Tramite(SistemaEnviosDbContext db)
    {
        const string RolTramite = "Tramite y Archivo";
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, "Ana Marte", [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator());
    }

    /// <summary>Carmen Rosario, de Transportación (o el usuario indicado).</summary>
    internal static RecepcionSedeService Servicio(SistemaEnviosDbContext db, TimeProvider? reloj = null, IUserContext? usuario = null,
        bool permitirEntregaPropia = false)
    {
        usuario ??= new FakeUserContextConNombre(UsuarioTransportacion, "Carmen Rosario", [RolTransportacion]);
        return new RecepcionSedeService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), new MaquinaEstados(db),
            new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecibirEnSedeRequestValidator(),
            Options.Create(new RecepcionSedeOpciones { PermitirConfirmarEntregaPropia = permitirEntregaPropia }));
    }
}
