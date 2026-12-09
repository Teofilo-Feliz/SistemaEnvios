using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// El filtro avanzado de envíos se resuelve en el servidor. Antes el navegador solo mandaba las
/// reglas "es" del primer nivel: "no es", "contiene", los grupos y el "O" se ignoraban y la
/// lista salía completa como si hubiera filtrado.
/// </summary>
public sealed class FiltroAvanzadoEnviosTests
{
    private static readonly Guid UsuarioId = Guid.Parse("2b7c9e41-5d63-4a8f-9e12-7f0c3a6d8b54");

    // Sembrado: ENV-0001..0003 en tránsito, 0004..0005 recibidos, 0006..0008 en filial.
    // Observaciones solo en 0001 ("pantalla rota") y 0006 ("urgente").

    [Fact]
    public async Task NoEsExcluyeElEstado()
    {
        var (db, ids) = await SembrarAsync();
        await using var _ = db;

        var total = await ContarAsync(db, Regla("estadoEnvioId", "notEquals", ids.Transito));

        Assert.Equal(5, total);
    }

    [Fact]
    public async Task ContieneBuscaDentroDelTextoYToleraObservacionesVacias()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(1, await ContarAsync(db, Regla("observaciones", "contains", "rota")));
        Assert.Equal(7, await ContarAsync(db, Regla("observaciones", "notContains", "rota")));
        Assert.Equal(6, await ContarAsync(db, Regla("observaciones", "empty", "")));
        Assert.Equal(1, await ContarAsync(db, Regla("numeroEnvio", "endsWith", "0007")));
    }

    [Fact]
    public async Task ElOEntreReglasDelPrimerNivelSuma()
    {
        var (db, ids) = await SembrarAsync();
        await using var _ = db;

        var filtro = $$"""
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "estadoEnvioId", "operator": "equals", "value": "{{ids.Transito}}" },
              { "type": "rule", "logic": "OR",  "field": "estadoEnvioId", "operator": "equals", "value": "{{ids.Recibido}}" } ] }
            """;

        Assert.Equal(5, await ContarConFiltroAsync(db, filtro));
    }

    [Fact]
    public async Task ElYPesaMasQueElO()
    {
        var (db, ids) = await SembrarAsync();
        await using var _ = db;

        // (en tránsito Y número 0001) O en filial = 1 + 3
        var filtro = $$"""
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "estadoEnvioId", "operator": "equals", "value": "{{ids.Transito}}" },
              { "type": "rule", "logic": "AND", "field": "numeroEnvio", "operator": "equals", "value": "ENV-0001" },
              { "type": "rule", "logic": "OR",  "field": "estadoEnvioId", "operator": "equals", "value": "{{ids.EnFilial}}" } ] }
            """;

        Assert.Equal(4, await ContarConFiltroAsync(db, filtro));
    }

    [Fact]
    public async Task UnGrupoCombinaSusReglasConSuPropiaLogica()
    {
        var (db, ids) = await SembrarAsync();
        await using var _ = db;

        // Dirección hacia Tecnología Y (recibido O con "urgente")
        var filtro = $$"""
            { "logic": "AND", "rules": [
              { "type": "rule", "logic": "AND", "field": "direccion", "operator": "equals", "value": "1" },
              { "type": "group", "logic": "OR", "rules": [
                { "type": "rule", "field": "estadoEnvioId", "operator": "equals", "value": "{{ids.Recibido}}" },
                { "type": "rule", "field": "observaciones", "operator": "contains", "value": "urgente" } ] } ] }
            """;

        Assert.Equal(3, await ContarConFiltroAsync(db, filtro));
    }

    [Fact]
    public async Task LaReglaGlobalBuscaPorNombreDeEstadoYUbicacion()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(3, await ContarConFiltroAsync(db,
            """{ "logic": "AND", "rules": [ { "type": "global", "operator": "contains", "value": "tránsito" } ] }"""));
        Assert.Equal(8, await ContarConFiltroAsync(db,
            """{ "logic": "AND", "rules": [ { "type": "global", "operator": "contains", "value": "Santiago" } ] }"""));
    }

    [Fact]
    public async Task ElIdentificadorAdmiteComparaciones()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;
        var minimo = await db.Envios.MinAsync(x => x.EnvioId);

        Assert.Equal(6, await ContarAsync(db, Regla("envioId", "greaterThan", (minimo + 1).ToString())));
    }

    [Fact]
    public async Task UnaReglaSinValorNoFiltra()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(8, await ContarAsync(db, Regla("estadoEnvioId", "equals", "")));
    }

    [Theory]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "RowVersion", "operator": "equals", "value": "1" } ] }""")]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "estadoEnvioId", "operator": "contains", "value": "1" } ] }""")]
    [InlineData("""{ "logic": "AND", "rules": [ { "type": "rule", "field": "estadoEnvioId", "operator": "equals", "value": "uno" } ] }""")]
    [InlineData("""no es json""")]
    public async Task UnFiltroInvalidoSeRechazaEnVezDeIgnorarse(string filtro)
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Servicio(db).ConsultarAsync(new ConsultarEnviosRequest { Filtro = filtro });

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
    }

    private static string Regla(string campo, string operador, object valor) =>
        $$"""{ "logic": "AND", "rules": [ { "type": "rule", "logic": "AND", "field": "{{campo}}", "operator": "{{operador}}", "value": "{{valor}}" } ] }""";

    private static Task<int> ContarAsync(SistemaEnviosDbContext db, string filtro) =>
        ContarConFiltroAsync(db, filtro);

    private static async Task<int> ContarConFiltroAsync(SistemaEnviosDbContext db, string filtro)
    {
        var resultado = await Servicio(db).ConsultarAsync(new ConsultarEnviosRequest { Filtro = filtro, PageSize = 50 });
        Assert.True(resultado.IsSuccess, resultado.Error);
        return resultado.Value!.TotalItems;
    }

    private static EnvioService Servicio(SistemaEnviosDbContext db)
    {
        var usuario = FakeUserContext.Global(UsuarioId);
        return new EnvioService(
            new GenericRepository<Envio>(db), db, new UnitOfWork(db),
            new CrearEnvioRequestValidator(), new ActualizarEnvioRequestValidator(),
            usuario, AlcanceDePrueba.Crear(db, usuario),
            new CasoEquipoService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario)),
            ValidadorTicketDePrueba.QueAcepta(), SemaforoDePrueba.Crear(db));
    }

    private sealed record Estados(int Transito, int Recibido, int EnFilial);

    private static async Task<(SistemaEnviosDbContext Db, Estados Ids)> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var filial = new Ubicacion { Nombre = "Santiago", CodigoCentro = "F41", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var transito = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        var recibido = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTransportacion, Nombre = "Recibido por Transportación", Activo = true };
        var enFilial = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        db.AddRange(filial, tecnologia, transito, recibido, enFilial);
        await db.SaveChangesAsync();

        Envio Nuevo(int i, EstadoEnvio estado, string? observaciones = null) => new()
        {
            NumeroEnvio = $"ENV-{i:D4}",
            UbicacionOrigenId = filial.UbicacionId,
            UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaTecnologia,
            UsuarioSolicitanteId = UsuarioId,
            Observaciones = observaciones,
            FechaCreacion = DateTime.UtcNow.AddMinutes(-i)
        };
        db.Envios.AddRange(
            Nuevo(1, transito, "pantalla rota"), Nuevo(2, transito), Nuevo(3, transito),
            Nuevo(4, recibido), Nuevo(5, recibido),
            Nuevo(6, enFilial, "urgente"), Nuevo(7, enFilial), Nuevo(8, enFilial));
        await db.SaveChangesAsync();
        return (db, new Estados(transito.EstadoEnvioId, recibido.EstadoEnvioId, enFilial.EstadoEnvioId));
    }
}
