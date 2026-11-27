using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Hay estados que solo marcan un momento del historial: en la misma operación el envío pasa al
/// siguiente (el chofer confirma: RECIBIDO_CHOFER → EN_TRANSITO). Ningún envío se queda en ellos,
/// así que filtrar por uno siempre daba "sin resultados". El catálogo los marca para que el
/// filtro de estado actual no los ofrezca.
/// </summary>
public sealed class EstadosDePasoTests
{
    [Fact]
    public async Task ElCatalogoMarcaLosEstadosDePaso()
    {
        await using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        foreach (var codigo in new[]
                 {
                     EstadoEnvioCodigos.RecibidoPorChofer, EstadoEnvioCodigos.DespachadoPorTecnologia,
                     EstadoEnvioCodigos.DespachadoTransportePrivado, EstadoEnvioCodigos.EnTransito,
                     EstadoEnvioCodigos.EntregadoAChofer
                 })
            db.EstadosEnvio.Add(new EstadoEnvio { Codigo = codigo, Nombre = codigo, Activo = true });
        await db.SaveChangesAsync();
        var usuario = FakeUserContext.Global(Guid.NewGuid());

        var resultado = await new EstadoEnvioService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario))
            .ListarAsync(new ConsultarCatalogoRequest { PageSize = 50 });

        Assert.True(resultado.IsSuccess, resultado.Error);
        var dePaso = resultado.Value!.Items.Where(x => x.DePaso).Select(x => x.Codigo).Order().ToArray();
        Assert.Equal(
            new[]
            {
                EstadoEnvioCodigos.DespachadoPorTecnologia, EstadoEnvioCodigos.DespachadoTransportePrivado,
                EstadoEnvioCodigos.RecibidoPorChofer
            }.Order().ToArray(),
            dePaso);
    }
}
