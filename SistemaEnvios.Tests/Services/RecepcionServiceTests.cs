using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services;

public sealed class RecepcionServiceTests
{
    /// <summary>
    /// Una recepción empezada en la pantalla de siempre (antes de «Recibir envíos») se termina
    /// allí: lo ya verificado no se vuelve a pedir, y al cerrar los equipos pasan al destino y se
    /// liberan sus reservas. La pantalla de siempre ya no la completa.
    /// </summary>
    [Fact]
    public async Task CompletarRecepcion_MueveEquiposAlDestinoYLiberaReservas()
    {
        await using var db = CrearContexto();
        var usuarioId = Guid.NewGuid();
        var origen = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var destino = new Ubicacion { Nombre = "Filial", CodigoCentro = "FIL", Tipo = TipoUbicacionEnum.Filial, Activo = true };
        // La filial recibe desde EN_TRANSITO y termina en RECIBIDO_FILIAL, que ahora es final.
        var estadoActual = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        var estadoFinal = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoEnFilial, Nombre = "Recibido en filial", Activo = true, EsFinal = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(origen, destino, estadoActual, estadoFinal, tipo);
        await db.SaveChangesAsync();
        var equipo = new Equipo
        {
            Marca = "Marca",
            Modelo = "Modelo",
            TipoEquipoId = tipo.TipoEquipoId,
            UbicacionActualId = origen.UbicacionId
        };
        var envio = new Envio
        {
            NumeroEnvio = "ENV-RECEPCION",
            UbicacionOrigenId = origen.UbicacionId,
            UbicacionDestinoId = destino.UbicacionId,
            EstadoEnvioId = estadoActual.EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaFilial,
            UsuarioSolicitanteId = usuarioId
        };
        db.AddRange(equipo, envio);
        await db.SaveChangesAsync();
        var detalle = new EnvioEquipo
        {
            EnvioId = envio.EnvioId,
            EquipoId = equipo.EquipoId,
            NumeroTicket = "T-1",
            Observaciones = "Prueba",
            UsuarioSolicitanteId = usuarioId
        };
        var recepcion = new Recepcion
        {
            EnvioId = envio.EnvioId,
            EstadoRecepcion = EstadoRecepcionEnum.EnProceso,
            UsuarioQueAsignoId = usuarioId
        };
        db.AddRange(detalle, recepcion);
        await db.SaveChangesAsync();
        db.AddRange(
            new RecepcionEquipo
            {
                RecepcionId = recepcion.RecepcionId,
                EnvioEquipoId = detalle.EnvioEquipoId,
                EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Verificado
            },
            new ReservaEquipoEnvio
            {
                EquipoId = equipo.EquipoId,
                EnvioId = envio.EnvioId,
                FechaReserva = DateTime.UtcNow,
                UsuarioId = usuarioId
            },
            new TransicionEstadoEnvio
            {
                EstadoOrigenId = estadoActual.EstadoEnvioId,
                EstadoDestinoId = estadoFinal.EstadoEnvioId,
                Activo = true
            });
        await db.SaveChangesAsync();

        var enLaPantallaDeSiempre = await CrearServicio(db, usuarioId).CompletarAsync(recepcion.RecepcionId);
        var resultado = await RecepcionFilialDePrueba.Servicio(db, FakeUserContext.Global(usuarioId)).RecibirAsync(
            RecepcionFilialDePrueba.Pedido(ViaRecepcionFilialEnum.SinQr, null, RecepcionFilialDePrueba.Motivo,
                new RecogerEnvioRequest { EnvioId = envio.EnvioId, Equipos = [] }),
            RecepcionFilialDePrueba.Telefono);

        Assert.Equal(RecepcionFilialService.RecibirloDelChofer, enLaPantallaDeSiempre.Error);
        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(destino.UbicacionId, equipo.UbicacionActualId);
        Assert.Empty(await db.ReservasEquipoEnvio.ToListAsync());
        Assert.Equal(estadoFinal.EstadoEnvioId, envio.EstadoEnvioId);
    }

    private static RecepcionService CrearServicio(SistemaEnviosDbContext db, Guid usuarioId) => new(
        db,
        new UnitOfWork(db),
        new CrearRecepcionRequestValidator(),
        new VerificarEquipoRequestValidator(),
        new AsignarTecnicoRequestValidator(),
        FakeUserContext.Global(usuarioId), AlcanceDePrueba.Crear(db, FakeUserContext.Global(usuarioId)),
        new CasoEquipoService(db, new UnitOfWork(db), FakeUserContext.Global(usuarioId),
            AlcanceDePrueba.Crear(db, FakeUserContext.Global(usuarioId))));

    private static SistemaEnviosDbContext CrearContexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);
}
