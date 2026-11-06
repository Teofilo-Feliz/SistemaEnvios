using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using static SistemaEnvios.Tests.Services.Configuracion.ModuloConfiguracionTests;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// El historial se pagina en la base: una sola consulta une las dos tablas, ordena y trae solo la
/// página pedida, con el total para el paginador.
/// </summary>
public sealed class HistorialPaginadoTests
{
    [Fact]
    public void LaConsulta_SeTraduceAUnaSolaConsultaSql()
    {
        // Sin conexión: ToQueryString solo arma el SQL. Si EF no pudiera traducir la unión de las
        // dos tablas, lanzaría aquí y no en producción.
        using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer("Server=nadie;Database=nada;Trusted_Connection=True").Options);

        var sql = ConsultaHistorialConfiguracion.Construir(db, SeccionesConfiguracion.Glpi)
            .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id)
            .Skip(25).Take(25)
            .ToQueryString();

        Assert.Contains("UNION ALL", sql);
        Assert.Contains("OFFSET", sql);
        Assert.Contains("ParametrosSistemaHistorial", sql);
        Assert.Contains("CambiosConfiguracion", sql);
    }

    [Fact]
    public async Task Pagina_TraeSoloLasFilasPedidasYElTotal()
    {
        await using var db = await ContextoAsync();
        await SembrarAsync(db, cambios: 30, parametros: 12);

        var r = (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(
            new ConsultarHistorialConfiguracionRequest { Page = 2, PageSize = 10 })).Value!;

        Assert.Equal(42, r.TotalItems);
        Assert.Equal(5, r.TotalPages);
        Assert.Equal(10, r.Items.Count);
        Assert.Equal(r.Items.OrderByDescending(x => x.Fecha).Select(x => x.Fecha), r.Items.Select(x => x.Fecha));
    }

    [Fact]
    public async Task Paginas_NoRepitenNiPierdenFilas()
    {
        await using var db = await ContextoAsync();
        await SembrarAsync(db, cambios: 13, parametros: 9);
        var servicio = ModuloConfiguracionTests.Configuracion(db, Global);

        var vistas = new List<DateTime>();
        for (var page = 1; page <= 3; page++)
            vistas.AddRange((await servicio.ListarHistorialAsync(
                new ConsultarHistorialConfiguracionRequest { Page = page, PageSize = 10 })).Value!.Items.Select(x => x.Fecha));

        Assert.Equal(22, vistas.Count);
        Assert.Equal(22, vistas.Distinct().Count());
        Assert.Equal(vistas.OrderByDescending(x => x), vistas);
    }

    [Fact]
    public async Task FiltroPorSeccion_CuentaSoloEsaSeccion()
    {
        await using var db = await ContextoAsync();
        await SembrarAsync(db, cambios: 7, parametros: 4);

        var r = (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(
            new ConsultarHistorialConfiguracionRequest { Seccion = SeccionesConfiguracion.Alertas, PageSize = 2 })).Value!;

        Assert.Equal(4, r.TotalItems);
        Assert.Equal(2, r.Items.Count);
        Assert.All(r.Items, x => Assert.Equal(SeccionesConfiguracion.Alertas, x.Seccion));
        Assert.All(r.Items, x => Assert.EndsWith("minutos", x.ValorNuevo));
    }

    /// <summary>Cambios de tipos de equipo y de un tiempo de alertas, cada uno en un minuto distinto.</summary>
    private static async Task SembrarAsync(SistemaEnviosDbContext db, int cambios, int parametros)
    {
        var inicio = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < cambios; i++)
            db.CambiosConfiguracion.Add(new CambioConfiguracion
            {
                Seccion = SeccionesConfiguracion.TiposEquipo, Elemento = $"Tipo {i}", ValorNuevo = "Creado",
                UsuarioId = Admin, Fecha = inicio.AddMinutes(i * 2)
            });
        for (var i = 0; i < parametros; i++)
            db.ParametrosSistemaHistorial.Add(new ParametroSistemaHistorial
            {
                Codigo = ParametrosSistemaCodigos.MinAlertaEscaneo, ValorAnterior = 15 + i, ValorNuevo = 16 + i,
                UsuarioId = Admin, Fecha = inicio.AddMinutes(i * 2 + 1)
            });
        await db.SaveChangesAsync();
    }
}
