using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Dashboard;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Un equipo está donde está físicamente. La ubicación guardada solo se mueve al completar la
/// recepción, así que un equipo que ya llegó a su destino seguía diciendo el origen, y uno en la
/// base de Transportación decía "en camino". Lo pidieron las filiales: en el destino desde que llega.
/// </summary>
public sealed class PresenciaFisicaDeEquiposTests
{
    private static readonly Guid UsuarioId = Guid.Parse("7d2e9a14-6c3b-4f58-9e71-0a8b5c4d2f36");

    // De Azua: SN-LLEGO-AZUA volvió y ya está en la filial, sin verificar; SN-LLEGO-TEC ya está en
    // Tecnología, sin recibir; SN-EN-TRANSP está en la base de Transportación; SN-LOCAL no se movió.

    [Fact]
    public async Task ElQueYaLlegoALaFilialEstaEnLaFilialAunqueFalteVerificarlo()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        var local = await SeriesAsync(db, new ConsultarEquiposRequest { PageSize = 50 });
        var enFilial = await SeriesAsync(db, ConFiltro("dondeEsta", "enFilial"));
        var fuera = await SeriesAsync(db, ConFiltro("dondeEsta", "fuera"));
        var porUbicacion = await SeriesAsync(db, ConFiltro("ubicacionActualId", ids.Azua.ToString()));

        Assert.Equal(["SN-LLEGO-AZUA", "SN-LOCAL"], local);
        Assert.Equal(["SN-LLEGO-AZUA", "SN-LOCAL"], enFilial);
        Assert.Equal(["SN-EN-TRANSP", "SN-LLEGO-TEC"], fuera);
        Assert.Equal(["SN-LLEGO-AZUA", "SN-LOCAL"], porUbicacion);
    }

    [Fact]
    public async Task ElQueYaLlegoATecnologiaEstaEnTecnologiaAunqueFalteRecibirlo()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(["SN-LLEGO-TEC"], await SeriesAsync(db, ConFiltro("ubicacionActualId", ids.Tecnologia.ToString())));

        var ficha = await FichaAsync(db, "SN-LLEGO-TEC");
        Assert.True(ficha.PendienteDeRecibir);
        Assert.False(ficha.EnCamino);
        Assert.Equal("Tecnología", ficha.DestinoEnCamino);
        Assert.Equal("ENV-LLEGO-TEC", ficha.EnvioEnCamino);
    }

    [Fact]
    public async Task EnLaBaseDeTransportacionNoEstaEnCaminoNiEnNingunaDeLasDos()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        var ficha = await FichaAsync(db, "SN-EN-TRANSP");

        Assert.True(ficha.EnTransportacion);
        Assert.False(ficha.EnCamino);
        Assert.False(ficha.PendienteDeRecibir);
        Assert.DoesNotContain("SN-EN-TRANSP", await SeriesAsync(db, ConFiltro("ubicacionActualId", ids.Azua.ToString())));
        Assert.DoesNotContain("SN-EN-TRANSP", await SeriesAsync(db, ConFiltro("ubicacionActualId", ids.Tecnologia.ToString())));
    }

    [Fact]
    public async Task ElTableroCuentaLoQueEstaFisicamenteEnLaFilialYLoDeFuera()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;
        IUserContext u = Filial();

        var tablero = (await new DashboardService(db, AlcanceDePrueba.Crear(db, u), u, SemaforoDePrueba.Crear(db)).ObtenerFilialAsync()).Value!;

        // En la filial: SN-LOCAL y SN-LLEGO-AZUA. Fuera (caso abierto y no en la filial): los otros dos.
        Assert.Equal(2, tablero.EquiposEnFilial);
        Assert.Equal(2, tablero.EquiposFuera);
    }

    private static ConsultarEquiposRequest ConFiltro(string campo, string valor) => new()
    {
        PageSize = 50,
        IncluirFueraDeFilial = true,
        Filtro = $$"""{ "logic": "AND", "rules": [ { "type": "rule", "field": "{{campo}}", "operator": "equals", "value": "{{valor}}" } ] }"""
    };

    private static async Task<string?[]> SeriesAsync(SistemaEnviosDbContext db, ConsultarEquiposRequest request)
    {
        var resultado = await Servicio(db).ListarAsync(request);
        Assert.True(resultado.IsSuccess, resultado.Error);
        return [.. resultado.Value!.Items.Select(x => x.NumeroSerie).Order()];
    }

    private static async Task<EquipoResponse> FichaAsync(SistemaEnviosDbContext db, string serie)
    {
        var id = (await db.Equipos.SingleAsync(x => x.NumeroSerie == serie)).EquipoId;
        return (await Servicio(db).ObtenerAsync(id)).Value!;
    }

    private static IUserContext Filial() => new FakeUserContext(UsuarioId, "1,AZUA", roles: ["Administrador de Filial"]);

    private static EquipoService Servicio(SistemaEnviosDbContext db)
    {
        var u = Filial();
        return new EquipoService(db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(), u, AlcanceDePrueba.Crear(db, u));
    }

    private sealed record Ids(int Azua, int Tecnologia);

    private static async Task<(SistemaEnviosDbContext, Ids)> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var laptop = new TipoEquipo { Nombre = "Laptop", Activo = true };
        EstadoEnvio Estado(string codigo) => new() { Codigo = codigo, Nombre = codigo, Activo = true };
        var pendienteFilial = Estado(EstadoEnvioCodigos.PendienteRecepcionFilial);
        var esperaTec = Estado(EstadoEnvioCodigos.EnEsperaDeTecnologia);
        var recibidoTransp = Estado(EstadoEnvioCodigos.RecibidoPorTransportacion);
        var recibidoTec = Estado(EstadoEnvioCodigos.RecibidoPorTecnologia);
        db.AddRange(azua, tecnologia, laptop, pendienteFilial, esperaTec, recibidoTransp, recibidoTec);
        await db.SaveChangesAsync();

        Equipo NuevoEquipo(string serie, Ubicacion donde) => new()
        {
            TipoEquipoId = laptop.TipoEquipoId, UbicacionActualId = donde.UbicacionId, NumeroSerie = serie, Marca = "Dell", Modelo = serie
        };
        // La ubicación guardada es la de antes de salir: la recepción es lo único que la mueve.
        var llegoAzua = NuevoEquipo("SN-LLEGO-AZUA", tecnologia);
        var llegoTec = NuevoEquipo("SN-LLEGO-TEC", azua);
        var enTransp = NuevoEquipo("SN-EN-TRANSP", azua);
        var local = NuevoEquipo("SN-LOCAL", azua);
        db.Equipos.AddRange(llegoAzua, llegoTec, enTransp, local);

        Envio NuevoEnvio(string numero, Ubicacion origen, Ubicacion destino, EstadoEnvio estado, DireccionEnvioEnum direccion) => new()
        {
            NumeroEnvio = numero, UbicacionOrigenId = origen.UbicacionId, UbicacionDestinoId = destino.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId, Direccion = direccion, UsuarioSolicitanteId = UsuarioId
        };
        var idaDelQueVuelve = NuevoEnvio("ENV-IDA", azua, tecnologia, recibidoTec, DireccionEnvioEnum.HaciaTecnologia);
        var vuelta = NuevoEnvio("ENV-VUELTA", tecnologia, azua, pendienteFilial, DireccionEnvioEnum.HaciaFilial);
        var aTec = NuevoEnvio("ENV-LLEGO-TEC", azua, tecnologia, esperaTec, DireccionEnvioEnum.HaciaTecnologia);
        var enBase = NuevoEnvio("ENV-TRANSP", azua, tecnologia, recibidoTransp, DireccionEnvioEnum.HaciaTecnologia);
        db.Envios.AddRange(idaDelQueVuelve, vuelta, aTec, enBase);
        await db.SaveChangesAsync();

        EnvioEquipo Movimiento(Envio envio, Equipo equipo, string ticket, int? origen = null) => new()
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = ticket, EnvioEquipoOrigenId = origen,
            UsuarioSolicitanteId = UsuarioId, Observaciones = "x", FechaCreacion = DateTime.UtcNow.AddDays(-2)
        };
        var apertura = Movimiento(idaDelQueVuelve, llegoAzua, "T-1");
        db.EnvioEquipos.AddRange(apertura, Movimiento(aTec, llegoTec, "T-2"), Movimiento(enBase, enTransp, "T-3"));
        await db.SaveChangesAsync();
        db.EnvioEquipos.Add(Movimiento(vuelta, llegoAzua, "T-1", apertura.EnvioEquipoId));

        ReservaEquipoEnvio Reserva(Envio envio, Equipo equipo) => new()
        {
            EquipoId = equipo.EquipoId, EnvioId = envio.EnvioId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId
        };
        db.ReservasEquipoEnvio.AddRange(Reserva(vuelta, llegoAzua), Reserva(aTec, llegoTec), Reserva(enBase, enTransp));
        await db.SaveChangesAsync();
        return (db, new Ids(azua.UbicacionId, tecnologia.UbicacionId));
    }
}
