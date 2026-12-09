using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El inventario de Tecnología contra el motor real.
///
/// El proveedor InMemory ejecuta cualquier LINQ en memoria, así que una consulta que SQL Server no
/// sepa traducir pasa verde en las pruebas unitarias y revienta en QA. Esta lleva la expresión de
/// presencia física en Tecnología (armada a mano con <c>Expression</c>, con y sin
/// <c>ExceptoEnvioId</c>), la búsqueda por ticket con una subconsulta <c>Any</c> sobre los casos
/// abiertos y el ticket proyectado con <c>FirstOrDefault</c> sobre otra subconsulta: las formas que
/// pueden no traducirse.
///
/// Solo lee. El alcance va con un doble en vez del real porque el real siembra filas en
/// PerfilesPorPosicion, y esta prueba no escribe en la base a la que se conecte.
/// </summary>
public sealed class EquiposEnTecnologiaSqlServerTests
{
    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    /// <remarks>
    /// Cada fila es un árbol de consulta distinto: sin filtros, con filial asignada, con búsqueda
    /// (ticket por subconsulta) y con <c>ExceptoEnvioId</c> (la variante de la presencia que ignora
    /// la reserva de ese envío). El id de envío no tiene que existir: solo se prueba la traducción.
    /// </remarks>
    [SkippableTheory]
    [InlineData(null, null, null)]
    [InlineData(1, null, null)]
    [InlineData(null, "1", null)]
    [InlineData(null, null, 1)]
    public async Task LaConsultaDelInventarioSeTraduceASql(int? filialId, string? search, int? exceptoEnvioId)
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");

        await using var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>().UseSqlServer(Cadena).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);

        var servicio = new CasoEquipoService(
            db,
            new UnitOfWork(db),
            new FakeUserContext(Guid.NewGuid(), "1,AZUA", roles: ["Programador Senior"]),
            new AlcanceDeTecnologia());

        var resultado = await servicio.ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest
        {
            FilialId = filialId,
            Search = search,
            ExceptoEnvioId = exceptoEnvioId,
            PageSize = 5
        });

        Assert.True(resultado.IsSuccess, resultado.Error);

        // Lo que se comprueba es que la consulta corra y proyecte; cuántas filas haya depende de
        // la base a la que se apunte. El ticket puede venir null (asignado sin caso abierto), pero
        // todas tienen filial asignada.
        Assert.All(resultado.Value!.Items, x => Assert.True(x.FilialId > 0));
        if (filialId is int filial)
            Assert.All(resultado.Value!.Items, x => Assert.Equal(filial, x.FilialId));
    }

    /// <summary>Tecnología fija, para no tocar las tablas de autoridad de la base real.</summary>
    private sealed class AlcanceDeTecnologia : IAlcanceEnvios
    {
        public Task<PerfilAlcance> ResolverPerfilAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(PerfilAlcance.Tecnologia);

        public Task<IQueryable<Envio>> FiltrarAsync(IQueryable<Envio> query, CancellationToken cancellationToken = default) =>
            Task.FromResult(query);

        public Task<IQueryable<Equipo>> FiltrarEquiposAsync(IQueryable<Equipo> query, CancellationToken cancellationToken = default) =>
            Task.FromResult(query);

        public Task<Result> VerificarAsync(int envioId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> VerificarUbicacionAsync(int ubicacionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> VerificarFilialMapeadaAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }
}
