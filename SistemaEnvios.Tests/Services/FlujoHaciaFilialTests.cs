using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Flujo de Tecnología hacia filial:
///   PREPARACION_TECNOLOGIA -> DESPACHADO_TECNOLOGIA -> EN_TRANSPORTACION
///   -> (Transportación asigna chofer y le entrega con QR) ENTREGADO_CHOFER
///   -> (el chofer confirma) RECIBIDO_CHOFER -> EN_TRANSITO -> RECIBIDO_FILIAL (con o sin incidencia).
/// La entrega al chofer se prueba en Custodia/EntregaChoferServiceTests. Siguen fuera
/// TRANSPORTE_ASIGNADO, DESPACHADO_TRANSPORTACION y RECEPCION_VALIDADA_FILIAL.
/// </summary>
public sealed class FlujoHaciaFilialTests
{
    private static readonly Guid UsuarioId = Guid.Parse("8f69cd83-4ce7-46d8-a74f-f34ce7fd5ef2");

    [Fact]
    public async Task TecnologiaConfirmaLaEntregaYElEnvioQuedaEnTransportacion()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnPreparacionTecnologia);

        var resultado = await Estados(db).DespacharDesdeTecnologiaAsync(e.Envio.EnvioId);

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, e.Envio.EstadoEnvioId);
    }

    [Fact]
    public async Task AsignarChofer_DejaElEnvioEnTransportacionHastaEntregarloConQr()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransportacion);

        var resultado = await Transportes(db).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = e.Envio.EnvioId,
            TipoTransporteId = e.Tipo.TipoTransporteId,
            ChoferInternoId = e.Chofer.ChoferInternoId,
        });

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.EnTransportacion].EstadoEnvioId, e.Envio.EstadoEnvioId);
    }

    [Fact]
    public async Task AsignarChofer_NoEscribeHistorial()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransportacion);

        await Transportes(db).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = e.Envio.EnvioId,
            TipoTransporteId = e.Tipo.TipoTransporteId,
            ChoferInternoId = e.Chofer.ChoferInternoId,
        });

        var recorrido = await db.HistorialEstadosEnvio
            .Where(x => x.EnvioId == e.Envio.EnvioId)
            .OrderBy(x => x.HistorialEstadoEnvioId)
            .Select(x => x.EstadoEnvioId).ToListAsync();
        // Nombrar al chofer no es un cambio de manos: el envío sigue en Transportación.
        Assert.Empty(recorrido);
    }

    [Fact]
    public async Task AsignarChoferNoGeneraAvisos()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransportacion);

        await Transportes(db).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = e.Envio.EnvioId,
            TipoTransporteId = e.Tipo.TipoTransporteId,
            ChoferInternoId = e.Chofer.ChoferInternoId,
        });

        // El único aviso del sistema es el de llegada a Tecnología; asignar chofer no avisa.
        Assert.Empty(await db.Notificaciones.Where(x => x.EnvioId == e.Envio.EnvioId).ToListAsync());
    }

    /// <summary>
    /// Lo que viene hacia una filial lo trae un chofer: la pantalla de recepciones de siempre ya no lo
    /// recibe (lo manda a «Recibir envíos»), y allí la filial lo recibe aunque el chofer no haya
    /// marcado la entrega, indicando el motivo.
    /// </summary>
    [Fact]
    public async Task LaFilialRecibeDirectamenteDesdeEnTransito_EnRecibirDelChofer()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransito);

        var viejo = await Recepciones(db).CrearAsync(new CrearRecepcionRequest { EnvioId = e.Envio.EnvioId });
        var resultado = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, e.Envio.EnvioId, usuario: FakeUserContext.Global(UsuarioId));

        Assert.Equal(ErrorType.Conflict, viejo.ErrorType);
        Assert.Equal(RecepcionFilialService.RecibirloDelChofer, viejo.Error);
        Assert.True(resultado.IsSuccess, resultado.Error);
    }

    [Fact]
    public async Task LaRecepcionEnFilialTerminaEnRecibidoFilial()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransito);

        var resultado = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, e.Envio.EnvioId, usuario: FakeUserContext.Global(UsuarioId));

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.RecibidoEnFilial].EstadoEnvioId, e.Envio.EstadoEnvioId);
    }

    [Fact]
    public async Task LaRecepcionConIncidenciaTerminaEnSuPropioEstado()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransito);

        var resultado = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, e.Envio.EnvioId,
            ResultadoRecogidaEquipoEnum.Danado, "Llegó con la pantalla rota.", FakeUserContext.Global(UsuarioId));

        Assert.True(resultado.IsSuccess, resultado.Error);
        // El estado lo dice: quien mira la lista no debe abrir la recepción para enterarse.
        Assert.Equal(e.Estados[EstadoEnvioCodigos.RecibidoEnFilialConIncidencia].EstadoEnvioId, e.Envio.EstadoEnvioId);
        var recepcion = await db.Recepciones.FirstAsync(x => x.EnvioId == e.Envio.EnvioId);
        Assert.Equal(EstadoRecepcionEnum.CompletadaConIncidencia, recepcion.EstadoRecepcion);
    }

    [Fact]
    public async Task UnEnvioYaEnRutaNoAdmiteAsignarleTransporte()
    {
        await using var db = CrearContexto();
        var e = await SembrarAsync(db, EstadoEnvioCodigos.EnTransito);

        var resultado = await Transportes(db).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = e.Envio.EnvioId,
            TipoTransporteId = e.Tipo.TipoTransporteId,
            ChoferInternoId = e.Chofer.ChoferInternoId,
        });

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
    }

    private sealed record Escenario(
        Envio Envio, TipoTransporte Tipo, ChoferInterno Chofer,
        Dictionary<string, EstadoEnvio> Estados, int EnvioEquipoId);

    private static async Task<Escenario> SembrarAsync(SistemaEnviosDbContext db, string codigoInicial)
    {
        // El flujo nuevo completo, tal como debe quedar la tabla de transiciones.
        string[] codigos = [
            EstadoEnvioCodigos.EnPreparacionTecnologia, EstadoEnvioCodigos.DespachadoPorTecnologia,
            EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.EnTransito,
            EstadoEnvioCodigos.RecibidoEnFilial, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia];
        var estados = codigos.ToDictionary(c => c, c => new EstadoEnvio
        {
            Codigo = c,
            Nombre = c,
            Activo = true,
            EsFinal = c is EstadoEnvioCodigos.RecibidoEnFilial or EstadoEnvioCodigos.RecibidoEnFilialConIncidencia
        });
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var filial = new Ubicacion { Nombre = "Santiago", CodigoCentro = "F41", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tipo = new TipoTransporte { Codigo = "INTERNO", Nombre = "Interno", Estrategia = EstrategiaTransporteEnum.TransportacionInstitucional, Activo = true };
        var chofer = new ChoferInterno { NombreCompleto = "Chofer prueba", NumeroEmpleado = "EMP-1", Activo = true };
        var tipoEquipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(estados.Values);
        db.AddRange(tecnologia, filial, tipo, chofer, tipoEquipo);
        await db.SaveChangesAsync();

        (string De, string A)[] pasos = [
            (EstadoEnvioCodigos.EnPreparacionTecnologia, EstadoEnvioCodigos.DespachadoPorTecnologia),
            (EstadoEnvioCodigos.DespachadoPorTecnologia, EstadoEnvioCodigos.EnTransportacion),
            (EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.EnTransito),
            (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilial),
            (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia)];
        db.TransicionesEstadoEnvio.AddRange(pasos.Select(p => new TransicionEstadoEnvio
        {
            EstadoOrigenId = estados[p.De].EstadoEnvioId,
            EstadoDestinoId = estados[p.A].EstadoEnvioId,
            Activo = true
        }));

        var envio = new Envio
        {
            NumeroEnvio = "ENV-2026-FILIAL",
            UbicacionOrigenId = tecnologia.UbicacionId,
            UbicacionDestinoId = filial.UbicacionId,
            EstadoEnvioId = estados[codigoInicial].EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaFilial,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();

        var equipo = new Equipo { TipoEquipoId = tipoEquipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-1" };
        db.Equipos.Add(equipo);
        await db.SaveChangesAsync();
        var envioEquipo = new EnvioEquipo { EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "1001", UsuarioSolicitanteId = UsuarioId, Observaciones = "Equipo de prueba" };
        db.EnvioEquipos.Add(envioEquipo);
        await db.SaveChangesAsync();

        return new Escenario(envio, tipo, chofer, estados, envioEquipo.EnvioEquipoId);
    }

    private static TransporteService Transportes(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(UsuarioId);
        return new TransporteService(db, new UnitOfWork(db),
            new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
            u, AlcanceDePrueba.Crear(db, u));
    }

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(UsuarioId);
        return new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(UsuarioId);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }

    private static SistemaEnviosDbContext CrearContexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);
}
