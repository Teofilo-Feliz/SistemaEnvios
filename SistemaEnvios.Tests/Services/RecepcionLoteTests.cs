using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Recibir por lotes en Tecnología: el lote da todo por conforme, así que solo entra lo que nadie
/// ha reportado. Lo que trae una incidencia se queda fuera, con su motivo, para recibirlo a mano.
/// </summary>
public sealed class RecepcionLoteTests
{
    private static readonly Guid UsuarioId = Guid.Parse("8f69cd83-4ce7-46d8-a74f-f34ce7fd5ef2");

    [Fact]
    public async Task RecibeTodosLosEnviosConformes()
    {
        await using var db = await SembrarAsync();
        var a = await AgregarEnvioAsync(db, "ENV-A", 2);
        var b = await AgregarEnvioAsync(db, "ENV-B", 1);

        var resultado = await Servicio(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [a, b] });

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal([a, b], resultado.Value!.Recibidos);
        Assert.Empty(resultado.Value.Omitidos);
        var recibido = await IdEstadoAsync(db, EstadoEnvioCodigos.RecibidoPorTecnologia);
        Assert.All(await db.Envios.ToListAsync(), e => Assert.Equal(recibido, e.EstadoEnvioId));
        Assert.Equal(3, await db.RecepcionEquipos.CountAsync(x => x.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.Verificado));
        var tecnologia = await db.Ubicaciones.Where(x => x.Tipo == TipoUbicacionEnum.Tecnologia).Select(x => x.UbicacionId).FirstAsync();
        Assert.All(await db.Equipos.ToListAsync(), x => Assert.Equal(tecnologia, x.UbicacionActualId));
    }

    [Fact]
    public async Task UnEnvioConIncidenciaReportadaSeOmiteYLosDemasSeReciben()
    {
        await using var db = await SembrarAsync();
        var conIncidencia = await AgregarEnvioAsync(db, "ENV-MAL", 1);
        var bien = await AgregarEnvioAsync(db, "ENV-BIEN", 1);
        db.Incidencias.Add(new Incidencia
        {
            EnvioId = conIncidencia,
            EnvioEquipoId = db.EnvioEquipos.First(x => x.EnvioId == conIncidencia).EnvioEquipoId,
            Descripcion = "No apareció en el cambio de chofer.",
            Tipo = TiposIncidencia.Faltante
        });
        await db.SaveChangesAsync();

        var resultado = (await Servicio(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [conIncidencia, bien] })).Value!;

        Assert.Equal([bien], resultado.Recibidos);
        var omitido = Assert.Single(resultado.Omitidos);
        Assert.Equal(conIncidencia, omitido.EnvioId);
        Assert.Equal("ENV-MAL", omitido.NumeroEnvio);
        Assert.Contains("incidencias", omitido.Motivo);
        Assert.False(await db.Recepciones.AnyAsync(x => x.EnvioId == conIncidencia));
        var enTransportacion = await IdEstadoAsync(db, EstadoEnvioCodigos.RecibidoPorTransportacion);
        Assert.Equal(enTransportacion, (await db.Envios.FirstAsync(x => x.EnvioId == conIncidencia)).EstadoEnvioId);
    }

    [Fact]
    public async Task UnaRecepcionEmpezadaConEquiposConIncidenciaSeOmite()
    {
        await using var db = await SembrarAsync();
        var envioId = await AgregarEnvioAsync(db, "ENV-EMPEZADO", 2);
        var servicio = Servicio(db);
        var recepcionId = (await servicio.CrearAsync(new CrearRecepcionRequest { EnvioId = envioId })).Value;
        await servicio.VerificarEquipoAsync(new VerificarEquipoRequest
        {
            RecepcionId = recepcionId,
            EnvioEquipoId = db.EnvioEquipos.First(x => x.EnvioId == envioId).EnvioEquipoId,
            Estado = EstadoRecepcionEquipoEnum.VerificadoConIncidencia,
            Observaciones = "Pantalla partida."
        });

        var resultado = (await servicio.RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envioId] })).Value!;

        Assert.Empty(resultado.Recibidos);
        Assert.Contains("incidencia", Assert.Single(resultado.Omitidos).Motivo);
        Assert.Equal(1, await db.RecepcionEquipos.CountAsync());
    }

    [Fact]
    public async Task UnaRecepcionEmpezadaSinIncidenciasSeTerminaConLosEquiposQueFaltaban()
    {
        await using var db = await SembrarAsync();
        var envioId = await AgregarEnvioAsync(db, "ENV-A-MEDIAS", 2);
        var servicio = Servicio(db);
        var recepcionId = (await servicio.CrearAsync(new CrearRecepcionRequest { EnvioId = envioId })).Value;
        await servicio.VerificarEquipoAsync(new VerificarEquipoRequest
        {
            RecepcionId = recepcionId,
            EnvioEquipoId = db.EnvioEquipos.First(x => x.EnvioId == envioId).EnvioEquipoId,
            Estado = EstadoRecepcionEquipoEnum.Verificado
        });

        var resultado = (await servicio.RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envioId] })).Value!;

        Assert.Equal([envioId], resultado.Recibidos);
        Assert.Equal(2, await db.RecepcionEquipos.CountAsync(x => x.RecepcionId == recepcionId));
    }

    [Fact]
    public async Task UnEnvioHaciaFilialNoSeRecibeEnElLote()
    {
        await using var db = await SembrarAsync();
        var envioId = await AgregarEnvioAsync(db, "ENV-VUELTA", 1, DireccionEnvioEnum.HaciaFilial);

        var resultado = (await Servicio(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envioId] })).Value!;

        Assert.Empty(resultado.Recibidos);
        Assert.Contains("Tecnología", Assert.Single(resultado.Omitidos).Motivo);
    }

    [Fact]
    public async Task SiElFlujoNoPermiteCerrarloSeOmiteConElMotivo()
    {
        await using var db = await SembrarAsync();
        var envioId = await AgregarEnvioAsync(db, "ENV-SIN-PASO", 1);
        foreach (var t in db.TransicionesEstadoEnvio) t.Activo = false;
        await db.SaveChangesAsync();

        var resultado = (await Servicio(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envioId] })).Value!;

        Assert.Empty(resultado.Recibidos);
        Assert.Contains("administrador", Assert.Single(resultado.Omitidos).Motivo);
    }

    [Fact]
    public async Task UnLoteVacioSeRechaza()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [] });

        Assert.True(resultado.IsFailure);
    }

    // ---------- apoyo ----------

    private static Task<int> IdEstadoAsync(SistemaEnviosDbContext db, string codigo) =>
        db.EstadosEnvio.Where(x => x.Codigo == codigo).Select(x => x.EstadoEnvioId).FirstAsync();

    private static RecepcionService Servicio(SistemaEnviosDbContext db)
    {
        IUserContext u = FakeUserContext.Global(UsuarioId);
        var alcance = AlcanceDePrueba.Crear(db, u);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, alcance,
            new CasoEquipoService(db, new UnitOfWork(db), u, alcance));
    }

    private static async Task<int> AgregarEnvioAsync(
        SistemaEnviosDbContext db, string numero, int equipos,
        DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaTecnologia)
    {
        var tecnologia = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia);
        var filial = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Filial);
        var tipo = await db.TiposEquipo.FirstAsync();
        var haciaTecnologia = direccion == DireccionEnvioEnum.HaciaTecnologia;
        var estado = await IdEstadoAsync(db, haciaTecnologia ? EstadoEnvioCodigos.RecibidoPorTransportacion : EstadoEnvioCodigos.EnTransito);

        var envio = new Envio
        {
            NumeroEnvio = numero,
            UbicacionOrigenId = haciaTecnologia ? filial.UbicacionId : tecnologia.UbicacionId,
            UbicacionDestinoId = haciaTecnologia ? tecnologia.UbicacionId : filial.UbicacionId,
            EstadoEnvioId = estado,
            Direccion = direccion,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();

        for (var i = 0; i < equipos; i++)
        {
            var equipo = new Equipo
            {
                TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = filial.UbicacionId,
                Marca = "Dell", Modelo = "L1", NumeroSerie = $"{numero}-{i}"
            };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            db.EnvioEquipos.Add(new EnvioEquipo
            {
                EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId,
                NumeroTicket = $"{800 + i}", UsuarioSolicitanteId = UsuarioId, Observaciones = "Apertura del caso"
            });
        }
        await db.SaveChangesAsync();
        return envio.EnvioId;
    }

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var filial = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var enTransportacion = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTransportacion, Nombre = "Recibido por Transportación", Activo = true };
        var recibido = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTecnologia, Nombre = "Recibido por Tecnología", Activo = true, EsFinal = true };
        var conIncidencia = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, Nombre = "Recibido por Tecnología con incidencia", Activo = true, EsFinal = true };
        var transito = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(tecnologia, filial, enTransportacion, recibido, conIncidencia, transito, tipo);
        await db.SaveChangesAsync();

        db.TransicionesEstadoEnvio.AddRange(
            new TransicionEstadoEnvio { EstadoOrigenId = enTransportacion.EstadoEnvioId, EstadoDestinoId = recibido.EstadoEnvioId, Activo = true },
            new TransicionEstadoEnvio { EstadoOrigenId = enTransportacion.EstadoEnvioId, EstadoDestinoId = conIncidencia.EstadoEnvioId, Activo = true });
        await db.SaveChangesAsync();
        return db;
    }
}
