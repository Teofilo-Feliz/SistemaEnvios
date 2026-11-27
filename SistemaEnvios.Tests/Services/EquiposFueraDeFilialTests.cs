using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// "Equipos fuera de la filial": lo que el tablero de la filial cuenta como fuera, ahora como
/// lista, con el estado en que va cada equipo y filtrable.
/// </summary>
public sealed class EquiposFueraDeFilialTests
{
    private static readonly Guid UsuarioId = Guid.Parse("c3a8e5f1-2b47-4d96-8e0a-61f9b2d7c435");

    // Sembrado en Azua: SN-VUELVE (fue a Tecnología y ya viene de vuelta, en tránsito),
    // SN-IDA (va a Tecnología, en tránsito), SN-ENTEC (llegó a Tecnología y espera volver),
    // SN-ESPERA (su envío espera al chofer), SN-CHOFER (entregado al chofer, que aún no confirma:
    // ya está fuera, lo tiene el chofer) y SN-CERRADO (caso cerrado). De Santiago: SN-AJENO (en camino) y
    // SN-AJENO-TEC (en Tecnología). Azua nunca debe ver los de Santiago.

    [Fact]
    public async Task ListaSoloLosCasosAbiertosDeSuFilial()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Servicio(db).ListarFueraDeMiFilialAsync(new ConsultarEquiposFueraRequest());

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(["SN-CHOFER", "SN-ENTEC", "SN-IDA", "SN-VUELVE"], resultado.Value!.Items.Select(x => x.NumeroSerie).Order());
    }

    [Fact]
    public async Task ElQueEsperaAlChoferSigueEnElLocalPeroElEntregadoAlChoferYaEstaFuera()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Servicio(db).ListarFueraDeMiFilialAsync(new ConsultarEquiposFueraRequest());

        Assert.DoesNotContain(resultado.Value!.Items, x => x.NumeroSerie == "SN-ESPERA");
        // Entregado al chofer, aunque no haya confirmado: lo tiene él, ya no está en la filial.
        Assert.Contains(resultado.Value.Items, x => x.NumeroSerie == "SN-CHOFER");
    }

    [Fact]
    public async Task ElEstadoEsElDelMovimientoMasReciente()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Servicio(db).ListarFueraDeMiFilialAsync(new ConsultarEquiposFueraRequest());

        var vuelve = resultado.Value!.Items.Single(x => x.NumeroSerie == "SN-VUELVE");
        Assert.Equal(EstadoEnvioCodigos.EnTransito, vuelve.EstadoCodigo);
        Assert.Equal((int)DireccionEnvioEnum.HaciaFilial, vuelve.Direccion);
        Assert.Equal("ENV-VUELTA", vuelve.NumeroEnvio);
        Assert.Equal("T-100", vuelve.NumeroTicket);
    }

    [Fact]
    public async Task SeFiltraPorSerialActivoMarcaYModelo()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        Assert.Equal(1, await ContarAsync(db, Regla("numeroSerie", "contains", "VUELVE")));
        Assert.Equal(1, await ContarAsync(db, Regla("codigoActivo", "equals", "A-2")));
        Assert.Equal(2, await ContarAsync(db, Regla("marca", "equals", "Dell")));
        Assert.Equal(1, await ContarAsync(db, Regla("modelo", "equals", "L1")));
    }

    [Fact]
    public async Task SeFiltraPorElEstadoActualDelEquipo()
    {
        var (db, estados) = await SembrarAsync();
        await using var __ = db;

        // SN-IDA y SN-VUELVE van en tránsito ahora (uno de ida, otro de vuelta). "Recibido por
        // Tecnología" es solo SN-ENTEC: SN-VUELVE pasó por ahí, pero ya viene de vuelta.
        Assert.Equal(2, await ContarAsync(db, Regla("estadoEnvioId", "equals", estados.Transito)));
        Assert.Equal(1, await ContarAsync(db, Regla("estadoEnvioId", "equals", estados.RecibidoTecnologia)));
    }

    [Fact]
    public async Task OtrosPerfilesNoLaPuedenPedir()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;
        IUserContext global = FakeUserContext.Global(UsuarioId);
        var servicio = new CasoEquipoService(db, new UnitOfWork(db), global, AlcanceDePrueba.Crear(db, global));

        var resultado = await servicio.ListarFueraDeMiFilialAsync(new ConsultarEquiposFueraRequest());

        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
    }

    // Pantalla de Equipos de la filial. En el local de Azua: SN-CERRADO y SN-ESPERA.
    // Fuera: SN-CHOFER, SN-VUELVE y SN-IDA (en camino) y SN-ENTEC (en Tecnología).

    [Fact]
    public async Task EquiposSinPedirLoDeFueraSigueMostrandoSoloElLocal()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Equipos(db).ListarAsync(new ConsultarEquiposRequest { PageSize = 50 });

        Assert.Equal(["SN-CERRADO", "SN-ESPERA"], resultado.Value!.Items.Select(x => x.NumeroSerie).Order());
    }

    [Fact]
    public async Task EquiposConLoDeFueraIncluyeLosSuyosConCasoAbiertoYLosMarca()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Equipos(db).ListarAsync(new ConsultarEquiposRequest { PageSize = 50, IncluirFueraDeFilial = true });

        // Ninguno de Santiago, ni el que va en camino ni el que está en Tecnología.
        Assert.Equal(["SN-CERRADO", "SN-CHOFER", "SN-ENTEC", "SN-ESPERA", "SN-IDA", "SN-VUELVE"],
            resultado.Value!.Items.Select(x => x.NumeroSerie).Order());
        Assert.Equal(["SN-CHOFER", "SN-ENTEC", "SN-IDA", "SN-VUELVE"], resultado.Value.Items.Where(x => x.FueraDeFilial).Select(x => x.NumeroSerie).Order());
        Assert.Equal(["SN-CHOFER", "SN-IDA", "SN-VUELVE"], resultado.Value.Items.Where(x => x.EnCamino).Select(x => x.NumeroSerie).Order());
    }

    [Theory]
    [InlineData("fuera", new[] { "SN-CHOFER", "SN-ENTEC", "SN-IDA", "SN-VUELVE" })]
    [InlineData("enFilial", new[] { "SN-CERRADO", "SN-ESPERA" })]
    public async Task EquiposSeFiltraPorDondeEsta(string dondeEsta, string[] esperados)
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;

        var resultado = await Equipos(db).ListarAsync(new ConsultarEquiposRequest
        {
            PageSize = 50, IncluirFueraDeFilial = true, Filtro = Regla("dondeEsta", "equals", dondeEsta)
        });

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(esperados, resultado.Value!.Items.Select(x => x.NumeroSerie).Order());
    }

    [Fact]
    public async Task EquiposPorUbicacionLaFilialVeSuLocalYLoSuyoEnTecnologiaNuncaLoDeOtra()
    {
        var (db, ids) = await SembrarAsync();
        await using var __ = db;

        async Task<IEnumerable<string?>> Series(int ubicacionId) =>
            (await Equipos(db).ListarAsync(new ConsultarEquiposRequest
            {
                PageSize = 50, IncluirFueraDeFilial = true, Filtro = Regla("ubicacionActualId", "equals", ubicacionId)
            })).Value!.Items.Select(x => x.NumeroSerie).Order();

        Assert.Equal(["SN-CERRADO", "SN-ESPERA"], await Series(ids.Azua));
        // SN-AJENO-TEC también está en Tecnología, pero es de Santiago.
        Assert.Equal(["SN-ENTEC"], await Series(ids.Tecnologia));
    }

    /// <summary>
    /// La ubicación guardada sigue siendo el origen hasta que reciban el equipo. La ficha (popup y
    /// detalle) decía "Ubicación actual: Azua" mientras la lista decía "En camino": las dos
    /// tienen que decir dónde está de verdad, y lo mismo.
    /// </summary>
    [Fact]
    public async Task LaFichaYElListadoDicenAdondeVaConQuienYEnQueEnvio()
    {
        var (db, _) = await SembrarAsync();
        await using var __ = db;
        var ida = await db.Equipos.SingleAsync(x => x.NumeroSerie == "SN-IDA");

        var ficha = (await Equipos(db).ObtenerAsync(ida.EquipoId)).Value!;
        var fila = (await Equipos(db).ListarAsync(new ConsultarEquiposRequest { PageSize = 50, IncluirFueraDeFilial = true }))
            .Value!.Items.Single(x => x.NumeroSerie == "SN-IDA");

        Assert.True(ficha.EnCamino);
        Assert.Equal("Tecnología", ficha.DestinoEnCamino);
        Assert.Equal("Juan Pérez", ficha.ResponsableEnCamino);
        Assert.Equal("ENV-IDA-2", ficha.EnvioEnCamino);
        Assert.Equal(ficha, fila);

        // En el local no va a ningún lado.
        var local = (await Equipos(db).ObtenerAsync((await db.Equipos.SingleAsync(x => x.NumeroSerie == "SN-ESPERA")).EquipoId)).Value!;
        Assert.False(local.EnCamino);
        Assert.Null(local.DestinoEnCamino);
    }

    private static EquipoService Equipos(SistemaEnviosDbContext db)
    {
        IUserContext u = new FakeUserContext(UsuarioId, "1,AZUA", roles: ["Administrador de Filial"]);
        return new EquipoService(db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(), u, AlcanceDePrueba.Crear(db, u));
    }

    private static string Regla(string campo, string operador, object valor) =>
        $$"""{ "logic": "AND", "rules": [ { "type": "rule", "logic": "AND", "field": "{{campo}}", "operator": "{{operador}}", "value": "{{valor}}" } ] }""";

    private static async Task<int> ContarAsync(SistemaEnviosDbContext db, string filtro)
    {
        var resultado = await Servicio(db).ListarFueraDeMiFilialAsync(new ConsultarEquiposFueraRequest { Filtro = filtro });
        Assert.True(resultado.IsSuccess, resultado.Error);
        return resultado.Value!.TotalItems;
    }

    private static CasoEquipoService Servicio(SistemaEnviosDbContext db)
    {
        IUserContext u = new FakeUserContext(UsuarioId, "1,AZUA", roles: ["Administrador de Filial"]);
        return new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }

    private sealed record Estados(int Transito, int RecibidoTecnologia, int Azua, int Tecnologia);

    private static async Task<(SistemaEnviosDbContext, Estados)> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "F41", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var laptop = new TipoEquipo { Nombre = "Laptop", Activo = true };
        var transito = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        var recibidoTec = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTecnologia, Nombre = "Recibido por Tecnología", Activo = true };
        var enFilial = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        var entregadoChofer = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EntregadoAChofer, Nombre = "Entregado a chofer", Activo = true };
        db.AddRange(azua, santiago, tecnologia, laptop, transito, recibidoTec, enFilial, entregadoChofer);
        await db.SaveChangesAsync();

        Equipo NuevoEquipo(string serie, string activo, string marca, string modelo, Ubicacion donde) => new()
        {
            TipoEquipoId = laptop.TipoEquipoId, UbicacionActualId = donde.UbicacionId,
            NumeroSerie = serie, CodigoActivo = activo, Marca = marca, Modelo = modelo
        };
        var vuelve = NuevoEquipo("SN-VUELVE", "A-1", "Dell", "L1", tecnologia);
        var ida = NuevoEquipo("SN-IDA", "A-2", "Dell", "L2", azua);
        var cerrado = NuevoEquipo("SN-CERRADO", "A-3", "HP", "P1", azua);
        var espera = NuevoEquipo("SN-ESPERA", "A-5", "HP", "P3", azua);
        var ajeno = NuevoEquipo("SN-AJENO", "A-4", "HP", "P2", santiago);
        var chofer = NuevoEquipo("SN-CHOFER", "A-6", "HP", "P4", azua);
        var enTec = NuevoEquipo("SN-ENTEC", "A-7", "Lenovo", "M70", tecnologia);
        var ajenoTec = NuevoEquipo("SN-AJENO-TEC", "A-8", "Lenovo", "M80", tecnologia);
        db.Equipos.AddRange(vuelve, ida, cerrado, ajeno, espera, chofer, enTec, ajenoTec);

        Envio NuevoEnvio(string numero, Ubicacion origen, Ubicacion destino, EstadoEnvio estado, DireccionEnvioEnum direccion) => new()
        {
            NumeroEnvio = numero, UbicacionOrigenId = origen.UbicacionId, UbicacionDestinoId = destino.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId, Direccion = direccion, UsuarioSolicitanteId = UsuarioId
        };
        var idaVuelve = NuevoEnvio("ENV-IDA-1", azua, tecnologia, recibidoTec, DireccionEnvioEnum.HaciaTecnologia);
        var vuelta = NuevoEnvio("ENV-VUELTA", tecnologia, azua, transito, DireccionEnvioEnum.HaciaFilial);
        var idaSola = NuevoEnvio("ENV-IDA-2", azua, tecnologia, transito, DireccionEnvioEnum.HaciaTecnologia);
        var idaCerrada = NuevoEnvio("ENV-IDA-3", azua, tecnologia, recibidoTec, DireccionEnvioEnum.HaciaTecnologia);
        var idaAjena = NuevoEnvio("ENV-AJENO", santiago, tecnologia, transito, DireccionEnvioEnum.HaciaTecnologia);
        var porSalir = NuevoEnvio("ENV-ESPERA", azua, tecnologia, enFilial, DireccionEnvioEnum.HaciaTecnologia);
        var conChofer = NuevoEnvio("ENV-CHOFER", azua, tecnologia, entregadoChofer, DireccionEnvioEnum.HaciaTecnologia);
        var llegoTec = NuevoEnvio("ENV-IDA-4", azua, tecnologia, recibidoTec, DireccionEnvioEnum.HaciaTecnologia);
        var llegoTecAjeno = NuevoEnvio("ENV-AJENO-2", santiago, tecnologia, recibidoTec, DireccionEnvioEnum.HaciaTecnologia);
        db.Envios.AddRange(idaVuelve, vuelta, idaSola, idaCerrada, idaAjena, porSalir, conChofer, llegoTec, llegoTecAjeno);
        await db.SaveChangesAsync();

        EnvioEquipo Movimiento(Envio envio, Equipo equipo, string ticket, int? origen = null, DateTime? cierre = null) => new()
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = ticket, EnvioEquipoOrigenId = origen,
            FechaCierreCaso = cierre, UsuarioSolicitanteId = UsuarioId, Observaciones = "x",
            FechaCreacion = DateTime.UtcNow.AddDays(-3)
        };
        var apertura = Movimiento(idaVuelve, vuelve, "T-100");
        db.EnvioEquipos.AddRange(apertura, Movimiento(idaSola, ida, "T-200"),
            Movimiento(idaCerrada, cerrado, "T-300", cierre: DateTime.UtcNow), Movimiento(idaAjena, ajeno, "T-400"),
            Movimiento(porSalir, espera, "T-500"), Movimiento(conChofer, chofer, "T-600"),
            Movimiento(llegoTec, enTec, "T-700"), Movimiento(llegoTecAjeno, ajenoTec, "T-800"));
        // Todo envío activo reserva sus equipos: así el sistema sabe que salieron del local.
        ReservaEquipoEnvio Reserva(Envio envio, Equipo equipo) => new()
        {
            EquipoId = equipo.EquipoId, EnvioId = envio.EnvioId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId
        };
        db.ReservasEquipoEnvio.AddRange(Reserva(vuelta, vuelve), Reserva(idaSola, ida), Reserva(idaAjena, ajeno),
            Reserva(porSalir, espera), Reserva(conChofer, chofer));
        await db.SaveChangesAsync();
        db.EnvioEquipos.Add(Movimiento(vuelta, vuelve, "T-100", origen: apertura.EnvioEquipoId));
        await db.SaveChangesAsync();

        // SN-IDA va con un chofer interno: la ficha tiene que decir con quién.
        var transporte = new Transporte { EnvioId = idaSola.EnvioId, TipoTransporteId = 1, UsuarioCreacionId = UsuarioId };
        db.Transportes.Add(transporte);
        await db.SaveChangesAsync();
        db.TransportesInternos.Add(new TransporteInterno
        {
            TransporteId = transporte.TransporteId, ChoferInternoId = 1,
            NombreChoferAlMomento = "Juan Pérez", NumeroEmpleadoAlMomento = "E-1"
        });
        await db.SaveChangesAsync();

        return (db, new Estados(transito.EstadoEnvioId, recibidoTec.EstadoEnvioId, azua.UbicacionId, tecnologia.UbicacionId));
    }
}
