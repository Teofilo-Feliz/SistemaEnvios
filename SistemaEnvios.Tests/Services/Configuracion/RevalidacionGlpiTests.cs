using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;
using static SistemaEnvios.Tests.Services.Configuracion.ModuloConfiguracionTests;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Qué pasa con los tickets que entraron sin validar cuando GLPI vuelve: el proceso automático
/// los valida, avisa una vez de los rechazados, y mientras la validación está apagada solo avisa
/// que GLPI responde, sin encenderla. Nunca toca el flujo del envío.
/// </summary>
public sealed class RevalidacionGlpiTests
{
    private static readonly TicketGlpi Valido = new(true, [new ItemDeTicketGlpi("Computer", 1)], 2);
    private static readonly TicketGlpi DosEquipos = new(true, [new ItemDeTicketGlpi("Computer", 1), new ItemDeTicketGlpi("Monitor", 2)], 2);

    [Fact]
    public async Task Proceso_ValidaElTicketANombreDelSistema()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");

        var r = await Procesador(db, new GlpiFijo(Valido)).RevisarAsync(default);

        Assert.Equal(1, r.Validados);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == fila.EnvioEquipoId);
        Assert.False(guardada.TicketSinValidar);
        Assert.Equal(UsuarioSistema.Id, guardada.UsuarioValidacionTicketId);
        Assert.Single(db.CambiosConfiguracion, x => x.UsuarioId == UsuarioSistema.Id);
        Assert.Empty(db.Notificaciones);
    }

    [Fact]
    public async Task Proceso_Rechazo_AvisaUnaSolaVezYNoInsisteElMismoDia()
    {
        await using var db = await ContextoAsync();
        await EquipoSinValidarAsync(db, "555");
        var glpi = new GlpiFijo(DosEquipos);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 6, 12, 0, 0));

        await Procesador(db, glpi, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromHours(1));
        await Procesador(db, glpi, reloj).RevisarAsync(default);

        var aviso = Assert.Single(db.Notificaciones);
        Assert.Equal((RevisionTicketGlpi.TipoAvisoRechazo, "TECNOLOGIA"), (aviso.Tipo, aviso.DestinatarioRol));
        Assert.Equal(1, glpi.Consultas);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync();
        Assert.True(guardada.TicketSinValidar);
        Assert.Contains("2 equipos", guardada.MotivoRechazoTicket);
    }

    [Fact]
    public async Task Proceso_Rechazo_SeVuelveAProbarAlDiaSiguiente()
    {
        await using var db = await ContextoAsync();
        await EquipoSinValidarAsync(db, "555");
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 6, 12, 0, 0));
        await Procesador(db, new GlpiFijo(DosEquipos), reloj).RevisarAsync(default);

        // Al día siguiente ya lo corrigieron en GLPI.
        reloj.Avanzar(TimeSpan.FromDays(1));
        var r = await Procesador(db, new GlpiFijo(Valido), reloj).RevisarAsync(default);

        Assert.Equal(1, r.Validados);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync();
        Assert.False(guardada.TicketSinValidar);
        Assert.Null(guardada.MotivoRechazoTicket);
    }

    [Fact]
    public async Task Proceso_Rechazo_EsperaLosDiasConfigurados()
    {
        await using var db = await ContextoAsync();
        await EquipoSinValidarAsync(db, "555");
        // Configuración → GLPI: volver a probar a los 3 días.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi, 3);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 6, 12, 0, 0));
        await Procesador(db, new GlpiFijo(DosEquipos), reloj).RevisarAsync(default);

        // Al día siguiente todavía no se pregunta.
        reloj.Avanzar(TimeSpan.FromDays(1));
        var glpi = new GlpiFijo(Valido);
        Assert.Equal(0, (await Procesador(db, glpi, reloj).RevisarAsync(default)).Validados);
        Assert.Equal(0, glpi.Consultas);

        // A los 3 días sí.
        reloj.Avanzar(TimeSpan.FromDays(2));
        Assert.Equal(1, (await Procesador(db, glpi, reloj).RevisarAsync(default)).Validados);
        Assert.False((await db.EnvioEquipos.AsNoTracking().SingleAsync()).TicketSinValidar);
    }

    [Fact]
    public async Task Proceso_GlpiNoResponde_NoCambiaNada()
    {
        await using var db = await ContextoAsync();
        await EquipoSinValidarAsync(db, "555");

        var r = await Procesador(db, new GlpiFijo(null)).RevisarAsync(default);

        Assert.True(r.GlpiNoResponde);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync();
        Assert.True(guardada.TicketSinValidar);
        Assert.Null(guardada.FechaRevisionTicket);
    }

    [Fact]
    public async Task Apagada_SiGlpiResponde_AvisaAlGlobalUnaVezYNoLaEnciende()
    {
        await using var db = await ContextoAsync();
        await ApagarGlpiAsync(db);
        await EquipoSinValidarAsync(db, "555");
        var reloj = new RelojDePrueba(DateTime.UtcNow.AddMinutes(1));

        var primera = await Procesador(db, new GlpiFijo(Valido), reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromMinutes(30));
        await Procesador(db, new GlpiFijo(Valido), reloj).RevisarAsync(default);

        Assert.True(primera.AvisoGlpiResponde);
        var aviso = Assert.Single(db.Notificaciones);
        Assert.Equal((RevisionTicketGlpi.TipoAvisoGlpiResponde, RevisionTicketGlpi.DestinoGlobal, (int?)null),
            (aviso.Tipo, aviso.DestinatarioRol, aviso.EnvioId));
        Assert.False((await ModuloConfiguracionTests.Configuracion(db, Global).ObtenerGlpiAsync()).Value!.Activa);
        Assert.True((await db.EnvioEquipos.AsNoTracking().SingleAsync()).TicketSinValidar);
    }

    [Fact]
    public async Task Apagada_SiGlpiSigueCaido_NoAvisa()
    {
        await using var db = await ContextoAsync();
        await ApagarGlpiAsync(db);

        var r = await Procesador(db, new GlpiFijo(null)).RevisarAsync(default);

        Assert.False(r.AvisoGlpiResponde);
        Assert.Empty(db.Notificaciones);
    }

    [Fact]
    public async Task Campana_ElAvisoDeGlpiRespondeSeCierraAlEncenderla()
    {
        await using var db = await ContextoAsync();
        await ApagarGlpiAsync(db);
        await Procesador(db, new GlpiFijo(Valido), new RelojDePrueba(DateTime.UtcNow.AddMinutes(1))).RevisarAsync(default);
        var campana = new NotificacionService(db, Global, AlcanceDePrueba.Crear(db, Global));

        var antes = (await campana.ListarMiasAsync(new ConsultarMisNotificacionesRequest())).Value!;
        Assert.True((await ModuloConfiguracionTests.Configuracion(db, Global).CambiarGlpiAsync(true)).IsSuccess);
        var despues = (await campana.ListarMiasAsync(new ConsultarMisNotificacionesRequest())).Value!;

        var aviso = Assert.Single(antes.Items);
        Assert.Null(aviso.EnvioId);
        Assert.Empty(despues.Items);
    }

    [Fact]
    public async Task Campana_ElAvisoDeRechazoSeCierraAlValidarse()
    {
        await using var db = await ContextoAsync();
        await EquipoSinValidarAsync(db, "555");
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 6, 12, 0, 0));
        await Procesador(db, new GlpiFijo(DosEquipos), reloj).RevisarAsync(default);
        var campana = new NotificacionService(db, Global, AlcanceDePrueba.Crear(db, Global));
        Assert.Single((await campana.ListarMiasAsync(new ConsultarMisNotificacionesRequest())).Value!.Items);

        reloj.Avanzar(TimeSpan.FromDays(1));
        await Procesador(db, new GlpiFijo(Valido), reloj).RevisarAsync(default);

        Assert.Empty((await campana.ListarMiasAsync(new ConsultarMisNotificacionesRequest())).Value!.Items);
    }

    [Fact]
    public async Task Corregir_CambiaElNumeroYLoValida()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");

        var r = await ModuloConfiguracionTests.Configuracion(db, Global, new GlpiFijo(Valido))
            .CorregirTicketAsync(fila.EnvioEquipoId, new CorregirTicketRequest { NumeroTicket = "888" });

        Assert.True(r.IsSuccess, r.Error);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync();
        Assert.Equal("888", guardada.NumeroTicket);
        Assert.False(guardada.TicketSinValidar);
        Assert.Contains(db.CambiosConfiguracion, x => x.ValorAnterior == "555" && x.ValorNuevo == "888");
    }

    [Fact]
    public async Task Corregir_SiGlpiRechazaElNuevo_NoCambiaNada()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");

        var r = await ModuloConfiguracionTests.Configuracion(db, Global, new GlpiFijo(TicketGlpi.NoEncontrado))
            .CorregirTicketAsync(fila.EnvioEquipoId, new CorregirTicketRequest { NumeroTicket = "888" });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        var guardada = await db.EnvioEquipos.AsNoTracking().SingleAsync();
        Assert.Equal("555", guardada.NumeroTicket);
        Assert.True(guardada.TicketSinValidar);
    }

    [Fact]
    public async Task Corregir_ConGlpiApagada_NoSePuede()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");
        await ApagarGlpiAsync(db);

        var r = await ModuloConfiguracionTests.Configuracion(db, Global, new GlpiFijo(Valido))
            .CorregirTicketAsync(fila.EnvioEquipoId, new CorregirTicketRequest { NumeroTicket = "888" });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    private static ProcesadorRevalidacionGlpi Procesador(SistemaEnviosDbContext db, GlpiFijo glpi, TimeProvider? reloj = null) =>
        new(db, glpi, reloj ?? TimeProvider.System, NullLogger<ProcesadorRevalidacionGlpi>.Instance);
}
