using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Sección Días laborables de Configuración: los días de la semana, el interruptor de tiempo
/// laboral y los feriados. Solo el Global los cambia, todo queda en el historial de
/// Configuración y el calendario recordado se olvida en cuanto cambia.
/// </summary>
public sealed class CalendarioLaboralTests
{
    private static readonly Guid Transportista = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000003");
    private static IUserContext Global => ModuloConfiguracionTests.Global;
    private static IUserContext DeTransportacion =>
        FakeUserContext.ConRoles(Transportista, "Encargado Transportación", 1, "Encargado Transportación");

    // ───────────── Lectura ─────────────

    [Fact]
    public async Task Obtener_muestraLoGuardado_noElValorPorOmision()
    {
        await using var db = await ContextoAsync();
        // El interruptor guardado está encendido aunque el respaldo sin fila sea apagado.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasLaborables, 31);
        db.DiasFeriados.AddRange(
            new DiaFeriado { Fecha = new DateOnly(2026, 12, 25), Nombre = "Navidad" },
            new DiaFeriado { Fecha = new DateOnly(2026, 11, 6), Nombre = "Día de la Constitución" });
        await db.SaveChangesAsync();

        var r = await Servicio(db, Global).ObtenerAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(31, r.Value!.DiasLaborables);
        Assert.True(r.Value.SoloTiempoLaboral);
        Assert.Equal(["Día de la Constitución", "Navidad"], r.Value.Feriados.Select(x => x.Nombre));
    }

    [Fact]
    public async Task Obtener_sinElScript_loDice()
    {
        await using var db = EscenarioCustodia.CrearContexto();

        var r = await Servicio(db, Global).ObtenerAsync();

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    // ───────────── Acceso ─────────────

    [Fact]
    public async Task NoGlobal_403()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, DeTransportacion);

        Assert.Equal(ErrorType.Forbidden, (await servicio.ObtenerAsync()).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.CambiarDiasAsync(31)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.CambiarModoAsync(false)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.ActualizarFeriadoAsync(1, Feriado(2026, 12, 25, "Navidad"))).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await servicio.QuitarFeriadoAsync(1)).ErrorType);
        Assert.Empty(db.CambiosConfiguracion);
    }

    // ───────────── Días de la semana ─────────────

    [Fact]
    public async Task DiasEnCero_400()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db, Global).CambiarDiasAsync(0);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Marque al menos un día laborable.", r.Error);
        Assert.Equal(63, await ValorAsync(db, ParametrosSistemaCodigos.DiasLaborables));
    }

    [Fact]
    public async Task DiasFueraDeLaSemana_400()
    {
        await using var db = await ContextoAsync();

        Assert.Equal(ErrorType.Validation, (await Servicio(db, Global).CambiarDiasAsync(128)).ErrorType);
    }

    [Fact]
    public async Task CambiarDias_registraEnHistorialConLosNombresDeLosDias()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db, Global).CambiarDiasAsync(0b001_0101);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(0b001_0101, await ValorAsync(db, ParametrosSistemaCodigos.DiasLaborables));
        var cambio = await db.CambiosConfiguracion.SingleAsync();
        Assert.Equal(
            (SeccionesConfiguracion.CalendarioLaboral, "Lunes a sábado", "Lunes, miércoles y viernes"),
            (cambio.Seccion, cambio.ValorAnterior, cambio.ValorNuevo));
        // No pasa también por el historial de parámetros: saldría repetido (y entre las alertas).
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Fact]
    public async Task CambiarDias_invalidaCache()
    {
        await using var db = await ContextoAsync();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var calendario = new CalendarioLaboralService(db, cache);
        Assert.Equal(63, (await calendario.ObtenerAsync()).DiasLaborables);

        var r = await Servicio(db, Global, calendario).CambiarDiasAsync(31);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(31, (await calendario.ObtenerAsync()).DiasLaborables);
    }

    [Fact]
    public async Task CambiarModo_registraEnHistorialEInvalidaCache()
    {
        await using var db = await ContextoAsync();
        var calendario = new CalendarioLaboralService(db, new MemoryCache(new MemoryCacheOptions()));
        Assert.True((await calendario.ObtenerAsync()).Activo);

        var r = await Servicio(db, Global, calendario).CambiarModoAsync(false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False((await calendario.ObtenerAsync()).Activo);
        var cambio = await db.CambiosConfiguracion.SingleAsync();
        Assert.Equal((SeccionesConfiguracion.CalendarioLaboral, "Encendido", "Apagado"),
            (cambio.Seccion, cambio.ValorAnterior, cambio.ValorNuevo));
    }

    [Fact]
    public async Task CambiarAlMismoValor_noDejaHistorial()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);

        Assert.True((await servicio.CambiarDiasAsync(63)).IsSuccess);
        Assert.True((await servicio.CambiarModoAsync(true)).IsSuccess);
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task ElCambioGenericoDeParametros_noEditaElCalendario()
    {
        // Así no hay un segundo camino que guarde los días sin olvidar el calendario recordado.
        await using var db = await ContextoAsync();
        var parametros = new ParametrosSistemaService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global), TimeProvider.System);

        var dias = await parametros.ActualizarAsync(ParametrosSistemaCodigos.DiasLaborables, new ActualizarParametroRequest { Valor = 31 });
        var modo = await parametros.ActualizarAsync(ParametrosSistemaCodigos.AlertasSoloTiempoLaboral, new ActualizarParametroRequest { Valor = 0 });

        Assert.Equal(ErrorType.NotFound, dias.ErrorType);
        Assert.Equal(ErrorType.NotFound, modo.ErrorType);
    }

    // ───────────── Feriados ─────────────

    [Fact]
    public async Task AgregarFeriado_registraEnHistorial()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db, Global).AgregarFeriadoAsync(Feriado(2026, 12, 25, "  Navidad  "));

        Assert.True(r.IsSuccess, r.Error);
        var feriado = await db.DiasFeriados.SingleAsync();
        Assert.Equal((r.Value, new DateOnly(2026, 12, 25), "Navidad"), (feriado.DiaFeriadoId, feriado.Fecha, feriado.Nombre));
        var cambio = await db.CambiosConfiguracion.SingleAsync();
        Assert.Equal((SeccionesConfiguracion.CalendarioLaboral, (string?)null, "25/12/2026 · Navidad"),
            (cambio.Seccion, cambio.ValorAnterior, cambio.ValorNuevo));
    }

    [Fact]
    public async Task FeriadoRepetido_400()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);
        Assert.True((await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).IsSuccess);

        var r = await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Otra"));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Ya hay un feriado en esa fecha.", r.Error);
        Assert.Single(db.DiasFeriados);
    }

    [Fact]
    public async Task Feriado_sinFechaOSinNombre_400()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);

        Assert.Equal(ErrorType.Validation,
            (await servicio.AgregarFeriadoAsync(new GuardarDiaFeriadoRequest { Fecha = null, Nombre = "Navidad" })).ErrorType);
        Assert.Equal(ErrorType.Validation, (await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "   "))).ErrorType);
        Assert.Equal(ErrorType.Validation, (await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, new string('x', 101)))).ErrorType);
        Assert.Empty(db.DiasFeriados);
    }

    [Fact]
    public async Task ActualizarFeriado_renombraYMueveLaFecha()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);
        var id = (await servicio.AgregarFeriadoAsync(Feriado(2026, 1, 26, "Día de Duarte"))).Value;

        var r = await servicio.ActualizarFeriadoAsync(id, Feriado(2026, 1, 25, "Natalicio de Duarte"));

        Assert.True(r.IsSuccess, r.Error);
        var feriado = await db.DiasFeriados.SingleAsync();
        Assert.Equal((new DateOnly(2026, 1, 25), "Natalicio de Duarte"), (feriado.Fecha, feriado.Nombre));
        var cambio = await db.CambiosConfiguracion.OrderByDescending(x => x.CambioConfiguracionId).FirstAsync();
        Assert.Equal(("26/01/2026 · Día de Duarte", "25/01/2026 · Natalicio de Duarte"), (cambio.ValorAnterior, cambio.ValorNuevo));
    }

    [Fact]
    public async Task ActualizarFeriado_aLaFechaDeOtro_400()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);
        Assert.True((await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).IsSuccess);
        var id = (await servicio.AgregarFeriadoAsync(Feriado(2026, 11, 6, "Constitución"))).Value;

        var r = await servicio.ActualizarFeriadoAsync(id, Feriado(2026, 12, 25, "Constitución"));

        Assert.Equal("Ya hay un feriado en esa fecha.", r.Error);
    }

    [Fact]
    public async Task ActualizarOQuitar_unFeriadoQueNoExiste_404()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);

        Assert.Equal(ErrorType.NotFound, (await servicio.ActualizarFeriadoAsync(99, Feriado(2026, 12, 25, "Navidad"))).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await servicio.QuitarFeriadoAsync(99)).ErrorType);
    }

    [Fact]
    public async Task QuitarFeriado_loBorraYQuedaLaConstancia()
    {
        await using var db = await ContextoAsync();
        var servicio = Servicio(db, Global);
        var id = (await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).Value;

        var r = await servicio.QuitarFeriadoAsync(id);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(db.DiasFeriados);
        var cambio = await db.CambiosConfiguracion.OrderByDescending(x => x.CambioConfiguracionId).FirstAsync();
        Assert.Equal(("25/12/2026 · Navidad", "Quitado"), (cambio.ValorAnterior, cambio.ValorNuevo));
    }

    [Fact]
    public async Task CambiarFeriados_invalidaCache()
    {
        await using var db = await ContextoAsync();
        var calendario = new CalendarioLaboralService(db, new MemoryCache(new MemoryCacheOptions()));
        Assert.Empty((await calendario.ObtenerAsync()).Feriados);
        var servicio = Servicio(db, Global, calendario);

        var id = (await servicio.AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).Value;
        Assert.Contains(new DateOnly(2026, 12, 25), (await calendario.ObtenerAsync()).Feriados);

        Assert.True((await servicio.ActualizarFeriadoAsync(id, Feriado(2026, 12, 24, "Nochebuena"))).IsSuccess);
        Assert.Equal([new DateOnly(2026, 12, 24)], (await calendario.ObtenerAsync()).Feriados);

        Assert.True((await servicio.QuitarFeriadoAsync(id)).IsSuccess);
        Assert.Empty((await calendario.ObtenerAsync()).Feriados);
    }

    [Fact]
    public async Task Historial_filtraPorLaSeccion()
    {
        await using var db = await ContextoAsync();
        Assert.True((await Servicio(db, Global).AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"))).IsSuccess);
        Assert.Contains(SeccionesConfiguracion.CalendarioLaboral, SeccionesConfiguracion.Todas);

        var historial = (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(
            new ConsultarHistorialConfiguracionRequest { Seccion = SeccionesConfiguracion.CalendarioLaboral })).Value!;

        Assert.Equal(1, historial.TotalItems);
    }

    [Fact]
    public async Task FalloAlGuardar_soloElIndiceUnicoEsFechaRepetida()
    {
        // Otro administrador puso un feriado en esa fecha entretanto: lo para el índice único. Un
        // fallo distinto (FK, corte de la base) sube tal cual, no se disfraza de fecha repetida.
        await using var db = await ContextoAsync();
        DiaFeriadoService ConFallo(Exception interna) => new(db,
            new ParentescosTests.UnidadQueFalla(new DbUpdateException("Error al guardar.", interna)), Global,
            AlcanceDePrueba.Crear(db, Global), new CalendarioLaboralService(db, new MemoryCache(new MemoryCacheOptions())),
            TimeProvider.System);

        var repetida = await ConFallo(new Exception(
                "Cannot insert duplicate key row in object 'dbo.DiasFeriados' with unique index 'UX_DiasFeriados_Fecha'."))
            .AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad"));
        await Assert.ThrowsAsync<DbUpdateException>(() => ConFallo(new Exception("Timeout expired."))
            .AgregarFeriadoAsync(Feriado(2026, 12, 25, "Navidad")));

        Assert.Equal(ErrorType.Validation, repetida.ErrorType);
        Assert.Equal("Ya hay un feriado en esa fecha.", repetida.Error);
    }

    // ───────────── Apoyo ─────────────

    private static async Task<SistemaEnviosDbContext> ContextoAsync()
    {
        var db = await ModuloConfiguracionTests.ContextoAsync();
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasLaborables, 63);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.AlertasSoloTiempoLaboral, 1);
        return db;
    }

    private static DiaFeriadoService Servicio(SistemaEnviosDbContext db, IUserContext usuario, CalendarioLaboralService? calendario = null) =>
        new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario),
            calendario ?? new CalendarioLaboralService(db, new MemoryCache(new MemoryCacheOptions())), TimeProvider.System);

    private static GuardarDiaFeriadoRequest Feriado(int anio, int mes, int dia, string nombre) =>
        new() { Fecha = new DateOnly(anio, mes, dia), Nombre = nombre };

    private static async Task<int> ValorAsync(SistemaEnviosDbContext db, string codigo) =>
        await db.ParametrosSistema.AsNoTracking().Where(x => x.Codigo == codigo).Select(x => x.Valor).SingleAsync();
}
