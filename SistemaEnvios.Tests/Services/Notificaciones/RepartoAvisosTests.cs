using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Notificaciones;

/// <summary>
/// Avisos uno por uno (Configuración → Notificaciones): el interceptor reparte cada aviso según
/// TiposAviso / TiposAvisoDestino al guardarlo, sin tocar los ~26 sitios que los crean. Con la
/// siembra, el día del despliegue nada cambia; un área agregada recibe una copia y se resuelve con
/// la regla del tipo; el Global ve cada evento una sola vez.
/// </summary>
public sealed class RepartoAvisosTests
{
    private const string Tecnologia = AvisosDeCustodia.DestinoTecnologia;
    private const string Transportacion = AvisosDeCustodia.DestinoTransportacion;
    private const string Tramite = AvisosDeCustodia.DestinoTramite;
    private const string Filial = AvisosDeCustodia.DestinoFilial;
    private const string Global = RevisionTicketGlpi.DestinoGlobal;

    private static readonly DateTime Ahora = new(2026, 12, 9, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Lo mismo que siembra 20261209_TiposAviso.sql: las áreas que emite hoy el código (todas de
    /// origen), bloqueados y sin Filial. Todos activos y con sonido.
    /// </summary>
    internal static readonly (string Codigo, string[] Origen, bool Bloqueado, bool AdmiteFilial)[] Siembra =
    [
        (AvisosDeCustodia.TipoDisponibleParaTecnologia, [Tecnologia], false, true),
        (AvisosDeCustodia.TipoDisponibleParaTramite, [Tramite], false, true),
        (AvisosDeCustodia.TipoEscaneoSinConfirmar, [Filial, Transportacion], false, true),
        (AvisosDeCustodia.TipoQrVencido, [Filial, Transportacion], false, true),
        (AvisosDeCustodia.TipoRecepcionPendiente, [Filial, Transportacion], false, true),
        (AvisosDeCustodia.TipoIncidenciaEnRuta, [Transportacion], false, true),
        (AvisosDeCustodia.TipoFaltanteEnCambio, [Transportacion], false, true),
        (AvisosDeCustodia.TipoFaltanteEnRecogida, [Transportacion], false, true),
        (AvisosDeCustodia.TipoProblemaEnRecepcionSede, [Transportacion], false, true),
        (AvisosDeCustodia.TipoSedeSinConfirmar, [Transportacion], false, true),
        (AvisosDeCustodia.TipoPorRecibirEnSede, [Transportacion], true, true),
        (AvisosDeCustodia.TipoPorRecibirEnFilial, [Filial], true, true),
        (AvisosDeCustodia.TipoProblemaEnRecepcionFilial, [Transportacion, Tecnologia], false, true),
        (AvisosDeCustodia.TipoPorAsignarChofer, [Transportacion], true, true),
        (AvisosDeCustodia.TipoViajeEmergencia, [Transportacion], false, false),
        (AvisosDeCustodia.TipoProblemaEnTecnologia, [Tramite], false, true),
        (AvisosDeCustodia.TipoRecepcionSinTramite, [Tramite], false, true),
        (AvisosDeCustodia.TipoSinRecoger, [Tramite], false, true),
        (AvisosDeCustodia.TipoTrasladoDemorado, [Tramite], false, true),
        (AvisosDeCustodia.TipoTecnologiaSinConfirmar, [Tecnologia, Tramite], false, true),
        (RevisionTicketGlpi.TipoAvisoRechazo, [Tecnologia], false, false),
        (RevisionTicketGlpi.TipoAvisoSinValidar, [Global], false, false),
        (RevisionTicketGlpi.TipoAvisoGlpiResponde, [Global], false, false),
    ];

    // ───────────── Interceptor ─────────────

    [Fact]
    public async Task TipoApagado_noSeGuarda()
    {
        var (db, _, _) = Contexto();
        Sembrar(db, AvisosDeCustodia.TipoSinRecoger, activo: false, destinos: [(Tramite, true, true)]);

        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(Envio(7), 4, Ahora));
        await db.SaveChangesAsync();

        Assert.Empty(db.Notificaciones);
    }

    [Fact]
    public async Task AreaAgregada_creaCopia()
    {
        var (db, cache, _) = Contexto();
        SembrarTodo(db);
        // Primer aviso con la siembra (y la caché ya cargada): solo a Trámite.
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(Envio(7), 4, Ahora));
        await db.SaveChangesAsync();
        Assert.Equal([Tramite], db.Notificaciones.Select(x => x.DestinatarioRol).ToList());

        // El Global agrega Tecnología: guardar invalida la caché, el siguiente ya sale con copia.
        var r = await Servicio(db, cache).GuardarAsync(AvisosDeCustodia.TipoSinRecoger,
            new GuardarTipoAvisoRequest { Activo = true, Suena = true, Areas = [Tramite, Tecnologia] });
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(Envio(8), 4, Ahora));
        await db.SaveChangesAsync();

        var avisos = await db.Notificaciones.AsNoTracking().Where(x => x.EnvioId == 8).ToListAsync();
        Assert.Equal([Tecnologia, Tramite], avisos.Select(x => x.DestinatarioRol).Order());
        // La copia es el mismo aviso: solo cambia a quién va.
        var original = avisos.Single(x => x.DestinatarioRol == Tramite);
        var copia = avisos.Single(x => x.DestinatarioRol == Tecnologia);
        Assert.Equal((original.Tipo, original.Titulo, original.Mensaje, original.EnvioId, original.FechaCreacion),
            (copia.Tipo, copia.Titulo, copia.Mensaje, copia.EnvioId, copia.FechaCreacion));
    }

    [Fact]
    public async Task AreaQuitada_quitaFila()
    {
        var (db, _, _) = Contexto();
        Sembrar(db, AvisosDeCustodia.TipoProblemaEnRecepcionFilial,
            destinos: [(Transportacion, true, true), (Tecnologia, false, true)]);

        db.Notificaciones.AddRange(AvisosDeCustodia.ProblemaEnRecepcionFilial(Envio(7), "Filial La Vega", 1, Ahora));
        await db.SaveChangesAsync();

        Assert.Equal([Transportacion], db.Notificaciones.Select(x => x.DestinatarioRol).ToList());
    }

    [Fact]
    public async Task ActivoSinAreas_quedaParaElGlobal()
    {
        var (db, _, _) = Contexto();
        // Activo, con su única área de origen apagada y ninguna agregada: la pantalla dice "solo lo
        // ve el Global". El aviso no desaparece: queda una fila para el Global (diseño §4.1).
        Sembrar(db, AvisosDeCustodia.TipoSinRecoger, destinos: [(Tramite, false, true)]);
        // Con dos áreas de origen apagadas, una sola fila para el Global, no una por área.
        Sembrar(db, AvisosDeCustodia.TipoProblemaEnRecepcionFilial,
            destinos: [(Transportacion, false, true), (Tecnologia, false, true)]);

        var aviso = AvisosDeCustodia.SinRecoger(Envio(7), 4, Ahora);
        db.Notificaciones.Add(aviso);
        db.Notificaciones.AddRange(AvisosDeCustodia.ProblemaEnRecepcionFilial(Envio(8), "Filial La Vega", 1, Ahora));
        await db.SaveChangesAsync();

        var guardados = await db.Notificaciones.AsNoTracking().ToListAsync();
        Assert.Equal([$"{AvisosDeCustodia.TipoProblemaEnRecepcionFilial}>{Global}", $"{AvisosDeCustodia.TipoSinRecoger}>{Global}"],
            guardados.Select(x => $"{x.Tipo}>{x.DestinatarioRol}").Order());
        var sinRecoger = guardados.Single(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger);
        Assert.Equal((aviso.Titulo, aviso.Mensaje, 7), (sinRecoger.Titulo, sinRecoger.Mensaje, sinRecoger.EnvioId!.Value));
    }

    [Fact]
    public async Task ActivoSinAreas_reintentoDelGuardado_unaSolaFilaParaElGlobal()
    {
        // Si el primer SaveChanges falla después de repartir (p. ej. un error de la base), el
        // reintento vuelve a pasar por el interceptor con las mismas filas: no debe dejar dos
        // filas del Global ni perder la que quedó.
        var cache = new MemoryCache(new MemoryCacheOptions());
        var falla = new FallarUnaVez();
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new SelloNombreEstadoInterceptor(),
                new RepartoAvisosInterceptor(cache, new LogDePrueba<RepartoAvisosInterceptor>()), falla)
            .Options);
        Sembrar(db, AvisosDeCustodia.TipoProblemaEnRecepcionFilial,
            destinos: [(Transportacion, false, true), (Tecnologia, false, true)]);

        db.Notificaciones.AddRange(AvisosDeCustodia.ProblemaEnRecepcionFilial(Envio(8), "Filial La Vega", 1, Ahora));
        falla.Armada = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        await db.SaveChangesAsync();

        var guardados = await db.Notificaciones.AsNoTracking().ToListAsync();
        Assert.Equal([Global], guardados.Select(x => x.DestinatarioRol).ToList());
    }

    /// <summary>Hace fallar el primer guardado después de armarse, como un error de la base.</summary>
    private sealed class FallarUnaVez : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Armada { get; set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Armada) return ValueTask.FromResult(result);
            Armada = false;
            throw new InvalidOperationException("Fallo simulado del guardado.");
        }
    }

    [Fact]
    public async Task CambioDeChofer_noReagregaFilial()
    {
        var (db, _, _) = Contexto();
        SembrarTodo(db);

        // Igual que ProcesadorAlertasCustodia en un cambio de chofer en ruta: solo Transportación,
        // porque la filial no entregó nada. La filial es área de origen: no se vuelve a agregar.
        db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(7, AvisosDeCustodia.TipoQrVencido,
                "QR vencido", "El QR venció.", Ahora)
            .Where(n => n.DestinatarioRol == Transportacion));
        await db.SaveChangesAsync();

        Assert.Equal([Transportacion], db.Notificaciones.Select(x => x.DestinatarioRol).ToList());
    }

    [Fact]
    public async Task TipoSinConfigurar_pasaYAvisa()
    {
        var (db, _, log) = Contexto();
        SembrarTodo(db);

        db.Notificaciones.Add(new Notificacion
        {
            EnvioId = 7, Tipo = "AVISO_NUEVO_SIN_SEMBRAR", Titulo = "Nuevo", Mensaje = "Aviso nuevo",
            DestinatarioRol = Transportacion, FechaCreacion = Ahora
        });
        await db.SaveChangesAsync();

        Assert.Single(db.Notificaciones);
        Assert.Contains(log.Mensajes, x => x.Nivel == LogLevel.Warning && x.Texto.Contains("AVISO_NUEVO_SIN_SEMBRAR"));
    }

    [Fact]
    public async Task Glpi_filaGlobalSiemprePasa()
    {
        var (db, _, _) = Contexto();
        // Aunque la fila GLOBAL quedara inactiva (no se puede desde la pantalla), su aviso pasa;
        // y un área agregada recibe su copia.
        Sembrar(db, RevisionTicketGlpi.TipoAvisoGlpiResponde, admiteFilial: false,
            destinos: [(Global, false, true), (Tecnologia, true, false)]);

        db.Notificaciones.Add(new Notificacion
        {
            Tipo = RevisionTicketGlpi.TipoAvisoGlpiResponde, Titulo = "GLPI responde de nuevo", Mensaje = "Vuelve a responder.",
            DestinatarioRol = Global, FechaCreacion = Ahora
        });
        await db.SaveChangesAsync();

        Assert.Equal([Global, Tecnologia], db.Notificaciones.Select(x => x.DestinatarioRol).Order().ToList());
    }

    [Fact]
    public async Task DosTicketsDelMismoEnvio_cadaUnoConSuCopia()
    {
        var (db, _, _) = Contexto();
        Sembrar(db, RevisionTicketGlpi.TipoAvisoRechazo, admiteFilial: false,
            destinos: [(Tecnologia, true, true), (Transportacion, true, false)]);

        // Revisar el envío entero: dos tickets rechazados, mismo tipo, envío y fecha; dos avisos.
        foreach (var ticket in new[] { "1001", "1002" })
            db.Notificaciones.Add(new Notificacion
            {
                EnvioId = 7, Tipo = RevisionTicketGlpi.TipoAvisoRechazo, Titulo = "Ticket rechazado por GLPI",
                Mensaje = $"El ticket {ticket} fue rechazado.", DestinatarioRol = Tecnologia, FechaCreacion = Ahora
            });
        await db.SaveChangesAsync();

        var avisos = await db.Notificaciones.AsNoTracking().ToListAsync();
        Assert.Equal(4, avisos.Count);
        Assert.All(avisos.GroupBy(x => x.Mensaje), g =>
            Assert.Equal([Tecnologia, Transportacion], g.Select(x => x.DestinatarioRol).Order()));
    }

    [Fact]
    public async Task EnvioNuevo_laCopiaVaAlMismoEnvio()
    {
        var (db, _, _) = Contexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        Sembrar(db, RevisionTicketGlpi.TipoAvisoSinValidar, admiteFilial: false,
            destinos: [(Global, true, true), (Tecnologia, true, false)]);
        // El aviso de tickets sin validar se agrega con el envío todavía sin guardar (sin id).
        var envio = new Envio
        {
            NumeroEnvio = "ENV-2026-12-000099", UbicacionOrigenId = e.Filial.UbicacionId, UbicacionDestinoId = e.Tecnologia.UbicacionId,
            EstadoEnvioId = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia,
            UsuarioSolicitanteId = EscenarioCustodia.UsuarioFilial
        };
        db.Envios.Add(envio);
        await RevisionTicketGlpi.AvisarSinValidarAsync(db, envio, default);
        await db.SaveChangesAsync();

        var avisos = await db.Notificaciones.AsNoTracking().ToListAsync();
        Assert.Equal([Global, Tecnologia], avisos.Select(x => x.DestinatarioRol).Order());
        Assert.All(avisos, x => Assert.Equal(envio.EnvioId, x.EnvioId));
    }

    [Fact]
    public async Task Siembra_elDiaDelDespliegueNoCambiaNada()
    {
        var (db, _, _) = Contexto();
        SembrarTodo(db);
        var envio = Envio(7);
        var emitidos = new List<Notificacion>
        {
            AvisosDeCustodia.DisponibleParaTecnologia(envio, Ahora),
            AvisosDeCustodia.DisponibleParaTramite(envio, Ahora),
            AvisosDeCustodia.ProblemaEnRuta(envio, "Ramón", "Accidente", "Choque leve", Ahora),
            AvisosDeCustodia.FaltanteEnCambio(7, envio.NumeroEnvio, "José", "Ramón", "1 laptop", Ahora),
            AvisosDeCustodia.FaltanteEnRecogida(envio, "1 faltante", Ahora),
            AvisosDeCustodia.ProblemaEnRecepcionSede(envio, "Ramón", "1 dañado", Ahora),
            AvisosDeCustodia.SedeSinConfirmar(envio, "Ramón", 30, Ahora),
            AvisosDeCustodia.PorRecibirEnSede(envio, "Ramón", Ahora),
            AvisosDeCustodia.PorRecibirEnFilial(envio, "Ramón", "Filial La Vega", Ahora),
            AvisosDeCustodia.PorAsignarChofer(envio, Ahora),
            AvisosDeCustodia.TecnologiaSinConfirmar(envio, "Ana", 30, Tecnologia, Ahora),
            AvisosDeCustodia.TecnologiaSinConfirmar(envio, "Ana", 30, Tramite, Ahora),
            AvisosDeCustodia.ProblemaEnTecnologia(envio, "Ana", "1 dañado", Ahora),
            AvisosDeCustodia.RecepcionSinTramite(envio, "Sin personal", Ahora),
            AvisosDeCustodia.SinRecoger(envio, 4, Ahora),
            AvisosDeCustodia.TrasladoDemorado(envio, "Ana", 4, Ahora),
        };
        emitidos.AddRange(AvisosDeCustodia.ProblemaEnRecepcionFilial(envio, "Filial La Vega", 1, Ahora));
        foreach (var tipo in AvisosDeCustodia.TiposCustodia)
            emitidos.AddRange(AvisosDeCustodia.AFilialYTransportacion(7, tipo, "Custodia", "Aviso de custodia", Ahora));
        emitidos.Add(new Notificacion
        {
            Tipo = RevisionTicketGlpi.TipoAvisoGlpiResponde, Titulo = "GLPI", Mensaje = "Responde", DestinatarioRol = Global, FechaCreacion = Ahora
        });
        emitidos.Add(new Notificacion
        {
            EnvioId = 7, Tipo = RevisionTicketGlpi.TipoAvisoSinValidar, Titulo = "GLPI", Mensaje = "Sin validar", DestinatarioRol = Global, FechaCreacion = Ahora
        });
        emitidos.Add(new Notificacion
        {
            EnvioId = 7, Tipo = RevisionTicketGlpi.TipoAvisoRechazo, Titulo = "GLPI", Mensaje = "Rechazado", DestinatarioRol = Tecnologia, FechaCreacion = Ahora
        });
        emitidos.Add(new Notificacion
        {
            SolicitudViajeEmergenciaId = 3, Tipo = AvisosDeCustodia.TipoViajeEmergencia, Titulo = "Viaje", Mensaje = "Emergencia",
            DestinatarioRol = Transportacion, FechaCreacion = Ahora
        });
        var esperado = emitidos.Select(x => $"{x.Tipo}>{x.DestinatarioRol}").Order().ToList();
        // Cada tipo sembrado se emitió al menos una vez: la prueba cubre la tabla entera.
        Assert.Equal(Siembra.Select(x => x.Codigo).Order(), emitidos.Select(x => x.Tipo).Distinct().Order());

        db.Notificaciones.AddRange(emitidos);
        await db.SaveChangesAsync();

        Assert.Equal(esperado, db.Notificaciones.AsNoTracking().AsEnumerable().Select(x => $"{x.Tipo}>{x.DestinatarioRol}").Order().ToList());
    }

    // ───────────── Configuración (servicio) ─────────────

    [Fact]
    public async Task Bloqueado_noSePuedeApagar_400()
    {
        var (db, cache, _) = Contexto();
        SembrarTodo(db);
        var servicio = Servicio(db, cache);

        var apagar = await servicio.GuardarAsync(AvisosDeCustodia.TipoPorRecibirEnSede,
            new GuardarTipoAvisoRequest { Activo = false, Suena = true, Areas = [Transportacion] });
        var sinOrigen = await servicio.GuardarAsync(AvisosDeCustodia.TipoPorRecibirEnSede,
            new GuardarTipoAvisoRequest { Activo = true, Suena = true, Areas = [Tecnologia] });
        var filialSinEnvio = await servicio.GuardarAsync(AvisosDeCustodia.TipoViajeEmergencia,
            new GuardarTipoAvisoRequest { Activo = true, Suena = true, Areas = [Transportacion, Filial] });

        Assert.Equal(ErrorType.Validation, apagar.ErrorType);
        Assert.Equal(ErrorType.Validation, sinOrigen.ErrorType);
        Assert.Equal(ErrorType.Validation, filialSinEnvio.ErrorType);
        Assert.Empty(db.CambiosConfiguracion);
        // En un bloqueado sí se pueden agregar áreas; queda en el historial.
        var agregar = await servicio.GuardarAsync(AvisosDeCustodia.TipoPorRecibirEnSede,
            new GuardarTipoAvisoRequest { Activo = true, Suena = false, Areas = [Transportacion, Tecnologia] });
        Assert.True(agregar.IsSuccess, agregar.Error);
        Assert.All(db.CambiosConfiguracion, x => Assert.Equal(SeccionesConfiguracion.Avisos, x.Seccion));
        Assert.Equal(2, db.CambiosConfiguracion.Count());
    }

    [Fact]
    public async Task Listar_soloGlobal_conSusAreas()
    {
        var (db, cache, _) = Contexto();
        SembrarTodo(db);

        var lista = await Servicio(db, cache).ListarAsync();
        var otro = FakeUserContext.ConRoles(Guid.NewGuid(), "Encargado Transportación", 1, "Encargado Transportación");
        var negado = await new TiposAvisoService(db, new UnitOfWork(db), otro, AlcanceDePrueba.Crear(db, otro), TimeProvider.System, cache)
            .ListarAsync();

        Assert.True(lista.IsSuccess, lista.Error);
        Assert.Equal(ErrorType.Forbidden, negado.ErrorType);
        var custodia = Assert.Single(lista.Value!, x => x.Codigo == AvisosDeCustodia.TipoQrVencido);
        // Las cuatro columnas de área, siempre; Global no es columna.
        Assert.Equal([Filial, Tecnologia, Tramite, Transportacion], custodia.Areas.Select(x => x.Rol).Order());
        Assert.Equal([Filial, Transportacion], custodia.Areas.Where(x => x.Activo).Select(x => x.Rol).Order());
        var glpi = Assert.Single(lista.Value!, x => x.Codigo == RevisionTicketGlpi.TipoAvisoGlpiResponde);
        Assert.DoesNotContain(glpi.Areas, x => x.Activo);
        Assert.False(glpi.AdmiteFilial);
    }

    [Fact]
    public async Task Reglas_TiposQueNoSuenan()
    {
        var (db, cache, _) = Contexto();
        SembrarTodo(db);
        // Con la siembra (todos suenan) la lista va vacía: suenan todos.
        Assert.Empty((await new ReglasOperacion(db).ObtenerAsync()).TiposQueNoSuenan!);
        await Servicio(db, cache).GuardarAsync(AvisosDeCustodia.TipoSinRecoger,
            new GuardarTipoAvisoRequest { Activo = true, Suena = false, Areas = [Tramite] });

        var reglas = await new ReglasOperacion(db).ObtenerAsync();

        // Solo el que se calló. Un tipo que no está en la tabla (un aviso nuevo sin sembrar) no
        // aparece en la lista, así que suena.
        Assert.Equal([AvisosDeCustodia.TipoSinRecoger], reglas.TiposQueNoSuenan!);
    }

    [Fact]
    public async Task Reglas_sinLaTablaDeAvisos_suenanTodos_sin500()
    {
        // El código publicado antes que su script: leer TiposAviso falla. Las reglas las piden todas
        // las pantallas: no fallan, y TiposQueNoSuenan = null quiere decir "suenan todos".
        await using var db = new SinTablaDeAvisos(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var log = new LogDePrueba<ReglasOperacion>();

        var reglas = await new ReglasOperacion(db, log).ObtenerAsync();

        Assert.Null(reglas.TiposQueNoSuenan);
        Assert.True(reglas.SonidoNotificacionesActivo);
        Assert.Contains(log.Mensajes, x => x.Nivel == LogLevel.Warning && x.Texto.Contains("TiposAviso"));
    }

    [Fact]
    public async Task FalloDeLectura_seReintentaALos10Segundos()
    {
        // Leer la tabla falla una vez (p. ej. un corte de la base): los avisos pasan tal cual y la
        // configuración vacía se recuerda poco, para no dejar de aplicar lo configurado un minuto.
        var reloj = new RelojDePrueba { UtcNow = Ahora };
        var cache = new MemoryCache(new MemoryCacheOptions { Clock = reloj });
        var log = new LogDePrueba<RepartoAvisosInterceptor>();
        await using var db = new TablaQueFalla(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new SelloNombreEstadoInterceptor(), new RepartoAvisosInterceptor(cache, log))
            .Options);
        Sembrar(db, AvisosDeCustodia.TipoSinRecoger, destinos: [(Tramite, true, true), (Tecnologia, true, false)]);

        db.Falla = true;
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(Envio(7), 4, Ahora));
        await db.SaveChangesAsync();
        db.Falla = false;
        reloj.UtcNow = Ahora.AddSeconds(11);
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(Envio(8), 4, Ahora));
        await db.SaveChangesAsync();

        Assert.Equal([Tramite], db.Notificaciones.Where(x => x.EnvioId == 7).Select(x => x.DestinatarioRol).ToList());
        Assert.Equal([Tecnologia, Tramite], db.Notificaciones.Where(x => x.EnvioId == 8).Select(x => x.DestinatarioRol).Order().ToList());
        Assert.Contains(log.Mensajes, x => x.Nivel == LogLevel.Error);
    }

    /// <summary>Un contexto cuya tabla de avisos falla mientras <see cref="Falla"/> está encendido.</summary>
    private sealed class TablaQueFalla(DbContextOptions<SistemaEnviosDbContext> opciones) : SistemaEnviosDbContext(opciones)
    {
        public bool Falla { get; set; }

        public override DbSet<TEntity> Set<TEntity>() =>
            Falla && typeof(TEntity) == typeof(TipoAviso)
                ? throw new InvalidOperationException("Timeout expired.")
                : base.Set<TEntity>();
    }

#pragma warning disable CS0618 // MemoryCacheOptions.Clock: el único modo de mover el reloj de la caché.
    private sealed class RelojDePrueba : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
#pragma warning restore CS0618

    /// <summary>Un contexto cuya tabla de avisos no existe (como una base sin el script).</summary>
    private sealed class SinTablaDeAvisos(DbContextOptions<SistemaEnviosDbContext> opciones) : SistemaEnviosDbContext(opciones)
    {
        public override DbSet<TEntity> Set<TEntity>() =>
            typeof(TEntity) == typeof(TipoAviso)
                ? throw new InvalidOperationException("Invalid object name 'dbo.TiposAviso'.")
                : base.Set<TEntity>();
    }

    // ───────────── Campana ─────────────

    [Fact]
    public async Task Global_veUnaSolaVezElMismoEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        // Un evento en tres roles (el de origen y dos copias), como lo deja el interceptor.
        foreach (var rol in new[] { Tramite, Tecnologia, Transportacion })
        {
            var aviso = AvisosDeCustodia.SinRecoger(envio, 4, Ahora);
            aviso.DestinatarioRol = rol;
            db.Notificaciones.Add(aviso);
        }
        await db.SaveChangesAsync();

        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()));
        var todas = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });

        Assert.Equal(1, global.TotalItems);
        Assert.Equal(1, todas.TotalItems);
        // La del área de origen (la primera que se guardó).
        Assert.Equal(Tramite, Assert.Single(global.Items).DestinatarioRol);
    }

    [Fact]
    public async Task Global_avisosDistintosDelMismoEnvio_losVeTodos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        foreach (var linea in db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId))
        {
            linea.TicketSinValidar = true;
            linea.MotivoRechazoTicket = "No existe";
        }
        // Dos tickets rechazados en la misma revisión (misma fecha): dos avisos distintos.
        foreach (var ticket in new[] { "1001", "1002" })
            db.Notificaciones.Add(new Notificacion
            {
                EnvioId = envio.EnvioId, Tipo = RevisionTicketGlpi.TipoAvisoRechazo, Titulo = "Ticket rechazado por GLPI",
                Mensaje = $"El ticket {ticket} fue rechazado.", DestinatarioRol = Tecnologia, FechaCreacion = Ahora
            });
        await db.SaveChangesAsync();

        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });

        Assert.Equal(2, global.TotalItems);
        Assert.All(global.Items, x => Assert.Equal(RevisionTicketGlpi.TipoAvisoRechazo, x.Tipo));
    }

    [Fact]
    public async Task Global_avisoSoloParaFilial_loVeUnaVez()
    {
        var (db, _, _) = Contexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        // "Envío sin recoger" con Trámite (su área de origen) apagado y Filial agregada: queda solo
        // para la filial. El Global ve todo lo que se crea: le llega una vez.
        Sembrar(db, AvisosDeCustodia.TipoSinRecoger, destinos: [(Tramite, false, true), (Filial, true, false)]);
        SembrarTodoMenos(db, AvisosDeCustodia.TipoSinRecoger);
        db.Notificaciones.Add(AvisosDeCustodia.SinRecoger(envio, 4, Ahora));
        // Y una alerta de custodia (filial + Transportación): una vez, la de Transportación.
        db.Notificaciones.AddRange(AvisosDeCustodia.AFilialYTransportacion(envio.EnvioId, AvisosDeCustodia.TipoQrVencido,
            "QR vencido", "El QR venció.", Ahora));
        await db.SaveChangesAsync();
        Assert.Equal([Filial], db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoSinRecoger).Select(x => x.DestinatarioRol).ToList());

        var global = await Campana(db, FakeUserContext.Global(Guid.NewGuid()), new() { IncluirResueltas = true });

        Assert.Equal(Filial, Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoSinRecoger).DestinatarioRol);
        Assert.Equal(Transportacion, Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoQrVencido).DestinatarioRol);
        Assert.Equal(2, global.TotalItems);
    }

    [Fact]
    public async Task CopiaEnAreaNueva_seResuelveConLaReglaDelTipo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        // Copia en Tecnología de "envío sin recoger": Trámite ya lo recogió, así que está resuelto
        // para Trámite y tiene que estarlo también para Tecnología, aunque el envío esté en un
        // estado que el aviso propio de Tecnología ("el envío la espera") daría por pendiente.
        Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite);
        Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tecnologia);
        // Y al revés: copia en Trámite de "envío esperando a Tecnología" usa la regla de Tecnología.
        var privado = await e.EnvioAsync(EstadoEnvioCodigos.EnEsperaDeTecnologia);
        Avisar(db, privado, AvisosDeCustodia.TipoDisponibleParaTecnologia, Tecnologia);
        Avisar(db, privado, AvisosDeCustodia.TipoDisponibleParaTecnologia, Tramite);

        Assert.DoesNotContain((await Campana(db, Perfil(db, PerfilAlcance.Tecnologia))).Items, x => x.Tipo == AvisosDeCustodia.TipoSinRecoger);
        Assert.Contains((await Campana(db, Perfil(db, PerfilAlcance.TramiteArchivo))).Items, x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTecnologia);
        // La lista "envíos esperando" de Tecnología solo trae sus propios avisos, no las copias.
        var lista = await Servicio(db, Perfil(db, PerfilAlcance.Tecnologia))
            .ListarAsync(new ConsultarNotificacionesRequest { Rol = Tecnologia });
        Assert.True(lista.IsSuccess, lista.Error);
        Assert.DoesNotContain(lista.Value!.Items, x => x.Tipo == AvisosDeCustodia.TipoSinRecoger);

        db.Envios.Single(x => x.EnvioId == privado.EnvioId).EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
        await db.SaveChangesAsync();
        Assert.DoesNotContain((await Campana(db, Perfil(db, PerfilAlcance.TramiteArchivo))).Items, x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTecnologia);
    }

    /// <summary>Por cada tipo de envío: el tipo, un área de origen y un área agregada.</summary>
    public static TheoryData<string, string, string> CopiasPorTipo => new()
    {
        { AvisosDeCustodia.TipoDisponibleParaTecnologia, Tecnologia, Tramite },
        { AvisosDeCustodia.TipoDisponibleParaTecnologia, Tecnologia, Filial },
        { AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Tecnologia },
        { AvisosDeCustodia.TipoEscaneoSinConfirmar, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoQrVencido, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoRecepcionPendiente, Filial, Tecnologia },
        { AvisosDeCustodia.TipoIncidenciaEnRuta, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoFaltanteEnCambio, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoFaltanteEnRecogida, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoProblemaEnRecepcionSede, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoSedeSinConfirmar, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoPorRecibirEnSede, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoPorRecibirEnFilial, Filial, Tecnologia },
        { AvisosDeCustodia.TipoProblemaEnRecepcionFilial, Transportacion, Tramite },
        { AvisosDeCustodia.TipoProblemaEnRecepcionFilial, Tecnologia, Filial },
        { AvisosDeCustodia.TipoPorAsignarChofer, Transportacion, Tecnologia },
        { AvisosDeCustodia.TipoProblemaEnTecnologia, Tramite, Tecnologia },
        { AvisosDeCustodia.TipoRecepcionSinTramite, Tramite, Tecnologia },
        { AvisosDeCustodia.TipoSinRecoger, Tramite, Tecnologia },
        { AvisosDeCustodia.TipoSinRecoger, Tramite, Filial },
        { AvisosDeCustodia.TipoTrasladoDemorado, Tramite, Tecnologia },
        { AvisosDeCustodia.TipoTecnologiaSinConfirmar, Tecnologia, Transportacion },
        { AvisosDeCustodia.TipoTecnologiaSinConfirmar, Tramite, Filial },
        { RevisionTicketGlpi.TipoAvisoRechazo, Tecnologia, Transportacion },
    };

    /// <summary>
    /// Una prueba por tipo: en cada estado del envío, la copia de un área agregada está pendiente
    /// exactamente cuando lo está la fila del área de origen.
    /// </summary>
    [Theory]
    [MemberData(nameof(CopiasPorTipo))]
    public async Task CopiaEnAreaNueva_mismoPendienteQueElOrigen_enCadaEstado(string tipo, string origen, string copia)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var linea = await db.EnvioEquipos.FirstAsync(x => x.EnvioId == envio.EnvioId);
        linea.TicketSinValidar = true;
        linea.MotivoRechazoTicket = "Rechazado";
        Avisar(db, envio, tipo, origen, DateTime.UtcNow);
        Avisar(db, envio, tipo, copia, DateTime.UtcNow);
        var deOrigen = Perfil(db, PerfilDe(origen));
        var deCopia = Perfil(db, PerfilDe(copia));

        foreach (var estado in e.Estados.Values)
        {
            db.ChangeTracker.Clear();
            db.Envios.Single(x => x.EnvioId == envio.EnvioId).EstadoEnvioId = estado.EstadoEnvioId;
            await db.SaveChangesAsync();

            var pendienteOrigen = await PendientesAsync(db, deOrigen, tipo);
            var pendienteCopia = await PendientesAsync(db, deCopia, tipo);

            Assert.True(pendienteOrigen == pendienteCopia,
                $"{tipo} en {estado.Codigo}: origen {origen} = {pendienteOrigen}, copia {copia} = {pendienteCopia}.");
        }
    }

    // ───────────── Ayudas ─────────────

    private static (SistemaEnviosDbContext Db, IMemoryCache Cache, LogDePrueba<RepartoAvisosInterceptor> Log) Contexto()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var log = new LogDePrueba<RepartoAvisosInterceptor>();
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new SelloNombreEstadoInterceptor(), new RepartoAvisosInterceptor(cache, log))
            .Options);
        return (db, cache, log);
    }

    private static void SembrarTodo(SistemaEnviosDbContext db) => SembrarTodoMenos(db, null);

    /// <summary>La siembra, salvo el tipo que la prueba ya configuró a su manera.</summary>
    private static void SembrarTodoMenos(SistemaEnviosDbContext db, string? excepto)
    {
        foreach (var (codigo, origen, bloqueado, admiteFilial) in Siembra.Where(x => x.Codigo != excepto))
            Sembrar(db, codigo, bloqueado: bloqueado, admiteFilial: admiteFilial,
                destinos: [.. origen.Select(rol => (rol, true, true))]);
    }

    private static void Sembrar(SistemaEnviosDbContext db, string codigo, bool activo = true, bool bloqueado = false,
        bool admiteFilial = true, (string Rol, bool Activo, bool DeOrigen)[]? destinos = null)
    {
        db.TiposAviso.Add(new TipoAviso
        {
            Codigo = codigo, Nombre = codigo, Descripcion = codigo, Activo = activo, Suena = true,
            Bloqueado = bloqueado, AdmiteFilial = admiteFilial,
            Destinos = [.. (destinos ?? []).Select(d => new TipoAvisoDestino { Codigo = codigo, Rol = d.Rol, Activo = d.Activo, DeOrigen = d.DeOrigen })]
        });
        db.SaveChanges();
        db.ChangeTracker.Clear();
    }

    private static Envio Envio(int id) => new() { EnvioId = id, NumeroEnvio = $"ENV-2026-12-{id:000000}" };

    private static void Avisar(SistemaEnviosDbContext db, Envio envio, string tipo, string rol, DateTime? fecha = null)
    {
        db.Notificaciones.Add(new Notificacion
        {
            EnvioId = envio.EnvioId, Tipo = tipo, Titulo = tipo, Mensaje = tipo, DestinatarioRol = rol, FechaCreacion = fecha ?? Ahora
        });
        db.SaveChanges();
    }

    private static TiposAvisoService Servicio(SistemaEnviosDbContext db, IMemoryCache cache)
    {
        var global = ModuloConfiguracionTests.Global;
        return new TiposAvisoService(db, new UnitOfWork(db), global, AlcanceDePrueba.Crear(db, global), TimeProvider.System, cache);
    }

    private static NotificacionService Servicio(SistemaEnviosDbContext db, IUserContext u) =>
        new(db, u, AlcanceDePrueba.Crear(db, u));

    private static async Task<Application.DTOs.Common.PaginaResponse<NotificacionResponse>> Campana(
        SistemaEnviosDbContext db, IUserContext u, ConsultarMisNotificacionesRequest? filtro = null)
    {
        db.ChangeTracker.Clear();
        var r = await Servicio(db, u).ListarMiasAsync(filtro ?? new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static Task<int> PendientesAsync(SistemaEnviosDbContext db, IUserContext u, string tipo) =>
        Servicio(db, u).ContarMiasPendientesAsync([tipo]);

    private static PerfilAlcance PerfilDe(string rol) => rol switch
    {
        Tecnologia => PerfilAlcance.Tecnologia,
        Transportacion => PerfilAlcance.Transportacion,
        Tramite => PerfilAlcance.TramiteArchivo,
        Filial => PerfilAlcance.Filial,
        _ => throw new ArgumentOutOfRangeException(nameof(rol))
    };

    /// <summary>Un usuario del perfil, con su posición mapeada (la filial, la del escenario).</summary>
    private static IUserContext Perfil(SistemaEnviosDbContext db, PerfilAlcance perfil)
    {
        var posicion = $"Prueba {perfil}";
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == posicion))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = posicion, Perfil = (byte)perfil });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), posicion, EscenarioCustodia.FilialExternaId, posicion);
    }

    private sealed class LogDePrueba<T> : ILogger<T>
    {
        public List<(LogLevel Nivel, string Texto)> Mensajes { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensajes.Add((logLevel, formatter(state, exception)));
    }
}
