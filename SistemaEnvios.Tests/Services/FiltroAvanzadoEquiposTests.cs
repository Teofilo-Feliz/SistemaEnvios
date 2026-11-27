using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// El filtro avanzado de Equipos se resuelve en el servidor. Antes solo usaba la primera regla de
/// texto (como búsqueda suelta) más tipo y ubicación con "es"; lo demás se ignoraba.
/// </summary>
public sealed class FiltroAvanzadoEquiposTests
{
    private static readonly Guid UsuarioId = Guid.Parse("5e1f8a27-3c94-4b6d-a0e3-9d2c7b4f1a68");

    // Sembrado: en Azua dos Dell (L1, L2) y un HP; en Tecnología un Lenovo. El Dell L2 ya salió de
    // Azua en un envío en tránsito: su ubicación sigue siendo Azua, pero no está ahí.

    [Fact]
    public async Task NoContieneExcluyeLaMarca()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(2, await ContarAsync(db, Regla("marca", "notContains", "Dell")));
    }

    [Fact]
    public async Task VariasReglasDeTextoSeCombinanEnVezDeUsarSoloLaPrimera()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var filtro = """
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "marca", "operator": "equals", "value": "Dell" },
              { "type": "rule", "logic": "AND", "field": "modelo", "operator": "equals", "value": "L1" } ] }
            """;

        Assert.Equal(1, await ContarAsync(db, filtro));
    }

    [Fact]
    public async Task UbicacionEsCuentaSoloLoQueSigueAhi()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(2, await ContarAsync(db, Regla("ubicacionActualId", "equals", ids.Azua)));
        Assert.Equal(2, await ContarAsync(db, Regla("ubicacionActualId", "notEquals", ids.Azua)));
    }

    [Fact]
    public async Task ElOYLosGruposFuncionan()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        // HP O (grupo: Lenovo O en Tecnología)
        var filtro = $$"""
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "marca", "operator": "equals", "value": "HP" },
              { "type": "rule", "logic": "OR",  "field": "marca", "operator": "equals", "value": "Lenovo" } ] }
            """;
        Assert.Equal(2, await ContarAsync(db, filtro));

        var conGrupo = $$"""
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "tipoEquipoId", "operator": "equals", "value": "{{ids.Laptop}}" },
              { "type": "group", "logic": "OR", "rules": [
                { "type": "rule", "field": "marca", "operator": "equals", "value": "HP" },
                { "type": "rule", "field": "modelo", "operator": "equals", "value": "L1" } ] } ] }
            """;
        Assert.Equal(1, await ContarAsync(db, conGrupo));
    }

    [Fact]
    public async Task LaReglaGlobalBuscaTambienPorTipoYUbicacion()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(1, await ContarAsync(db,
            """{ "logic": "AND", "rules": [ { "type": "global", "operator": "contains", "value": "Tecnolog" } ] }"""));
        Assert.Equal(3, await ContarAsync(db,
            """{ "logic": "AND", "rules": [ { "type": "global", "operator": "contains", "value": "Laptop" } ] }"""));
    }

    [Theory]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "UbicacionActual", "operator": "equals", "value": "1" } ] }""")]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "ubicacionActualId", "operator": "contains", "value": "1" } ] }""")]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "ubicacionActualId", "operator": "equals", "value": "Azua" } ] }""")]
    public async Task UnFiltroInvalidoSeRechaza(string filtro)
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Servicio(db).ListarAsync(new ConsultarEquiposRequest { Filtro = filtro });

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
    }

    private static string Regla(string campo, string operador, object valor) =>
        $$"""{ "logic": "AND", "rules": [ { "type": "rule", "logic": "AND", "field": "{{campo}}", "operator": "{{operador}}", "value": "{{valor}}" } ] }""";

    private static async Task<int> ContarAsync(SistemaEnviosDbContext db, string filtro)
    {
        var resultado = await Servicio(db).ListarAsync(new ConsultarEquiposRequest { Filtro = filtro, PageSize = 50 });
        Assert.True(resultado.IsSuccess, resultado.Error);
        return resultado.Value!.TotalItems;
    }

    private static EquipoService Servicio(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(UsuarioId);
        return new EquipoService(
            db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(),
            u, AlcanceDePrueba.Crear(db, u));
    }

    private sealed record Ids(int Azua, int Laptop);

    private static async Task<(SistemaEnviosDbContext, Ids)> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var laptop = new TipoEquipo { Nombre = "Laptop", Activo = true };
        var impresora = new TipoEquipo { Nombre = "Impresora", Activo = true };
        var transito = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        db.AddRange(azua, tecnologia, laptop, impresora, transito);
        await db.SaveChangesAsync();

        var l1 = new Equipo { TipoEquipoId = laptop.TipoEquipoId, UbicacionActualId = azua.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-1" };
        var l2 = new Equipo { TipoEquipoId = laptop.TipoEquipoId, UbicacionActualId = azua.UbicacionId, Marca = "Dell", Modelo = "L2", NumeroSerie = "SN-2" };
        var hp = new Equipo { TipoEquipoId = impresora.TipoEquipoId, UbicacionActualId = azua.UbicacionId, Marca = "HP", Modelo = "P1", NumeroSerie = "SN-3" };
        var lenovo = new Equipo { TipoEquipoId = laptop.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId, Marca = "Lenovo", Modelo = "M70", NumeroSerie = "SN-4" };
        db.Equipos.AddRange(l1, l2, hp, lenovo);

        var envio = new Envio
        {
            NumeroEnvio = "ENV-SALIO",
            UbicacionOrigenId = azua.UbicacionId,
            UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = transito.EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaTecnologia,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
        {
            EquipoId = l2.EquipoId, EnvioId = envio.EnvioId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId
        });
        await db.SaveChangesAsync();
        return (db, new Ids(azua.UbicacionId, laptop.TipoEquipoId));
    }
}
