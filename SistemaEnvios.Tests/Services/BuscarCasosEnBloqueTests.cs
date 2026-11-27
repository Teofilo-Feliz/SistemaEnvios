using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Guardar un envío buscaba el caso abierto de cada equipo por separado (dos consultas por
/// equipo, en serie). La búsqueda en bloque tiene que decir exactamente lo mismo que la de a uno.
/// </summary>
public sealed class BuscarCasosEnBloqueTests
{
    private static readonly Guid UsuarioId = Guid.Parse("4b8e1c27-9d36-4a5f-8e02-3c7d6a9b1f45");

    [Fact]
    public async Task DiceLoMismoQueBuscarDeAUno()
    {
        await using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tec = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        db.AddRange(azua, tec);
        await db.SaveChangesAsync();

        Equipo Nuevo(string serie) => new() { TipoEquipoId = 1, UbicacionActualId = tec.UbicacionId, Marca = "Dell", Modelo = "X", NumeroSerie = serie };
        var conVueltas = Nuevo("SN-1");
        var cerrado = Nuevo("SN-2");
        var sinCaso = Nuevo("SN-3");
        var asignado = Nuevo("SN-4");
        db.Equipos.AddRange(conVueltas, cerrado, sinCaso, asignado);
        Envio Envio(Ubicacion o, Ubicacion d, DireccionEnvioEnum dir) => new()
        {
            NumeroEnvio = Guid.NewGuid().ToString("N")[..12], UbicacionOrigenId = o.UbicacionId, UbicacionDestinoId = d.UbicacionId,
            EstadoEnvioId = 1, Direccion = dir, UsuarioSolicitanteId = UsuarioId
        };
        var ida = Envio(azua, tec, DireccionEnvioEnum.HaciaTecnologia);
        var vuelta = Envio(tec, azua, DireccionEnvioEnum.HaciaFilial);
        var asignacion = Envio(tec, azua, DireccionEnvioEnum.HaciaFilial);
        db.Envios.AddRange(ida, vuelta, asignacion);
        await db.SaveChangesAsync();

        EnvioEquipo Mov(Envio e, Equipo q, string t, int? origen = null, DateTime? cierre = null) => new()
        {
            EnvioId = e.EnvioId, EquipoId = q.EquipoId, NumeroTicket = t, EnvioEquipoOrigenId = origen,
            FechaCierreCaso = cierre, UsuarioSolicitanteId = UsuarioId, Observaciones = "x", FechaCreacion = DateTime.UtcNow
        };
        var apertura = Mov(ida, conVueltas, "T-1");
        db.EnvioEquipos.AddRange(apertura, Mov(ida, cerrado, "T-2", cierre: DateTime.UtcNow), Mov(asignacion, asignado, "T-4"));
        await db.SaveChangesAsync();
        db.EnvioEquipos.AddRange(Mov(vuelta, conVueltas, "T-1", apertura.EnvioEquipoId), Mov(ida, conVueltas, "T-1", apertura.EnvioEquipoId));
        await db.SaveChangesAsync();

        IUserContext u = FakeUserContext.Global(UsuarioId);
        var servicio = new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
        int[] ids = [conVueltas.EquipoId, cerrado.EquipoId, sinCaso.EquipoId, asignado.EquipoId];

        var enBloque = await servicio.BuscarAbiertosAsync(ids);

        foreach (var id in ids)
            Assert.Equal(await servicio.BuscarAbiertoAsync(id), enBloque[id]);
        Assert.Equal(3, enBloque[conVueltas.EquipoId]!.Movimientos);
        Assert.Null(enBloque[cerrado.EquipoId]);
        Assert.Null(enBloque[sinCaso.EquipoId]);
        // Asignación inicial: la filial del caso es el destino.
        Assert.Equal(azua.UbicacionId, enBloque[asignado.EquipoId]!.FilialId);
    }
}
