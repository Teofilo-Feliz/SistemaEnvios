using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Equipos;

/// <summary>
/// La filial dueña de un equipo es su <see cref="Equipo.UbicacionAsignadaId"/>: una filial solo
/// envía los suyos, Tecnología solo manda a una filial lo que está asignado a esa filial, y un
/// equipo descartado no va en ningún envío ni aparece para elegirlo.
/// </summary>
public sealed class EnvioSoloConEquiposAsignadosTests
{
    private static readonly Guid UsuarioId = Guid.Parse("3e9a1c55-7b42-4d0f-9c18-6a2e5f8b0d71");
    private const int FilialSantiago = 41;
    private const int FilialPuertoPlata = 42;

    [Fact]
    public async Task CrearDesdeFilial_EquipoDeOtraFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var ajeno = await EquipoAsync(db, "SN-PP-EN-SANTIAGO");

        var r = await EnvioService(db).CrearConEquiposAsync(Pedido(santiago, tecnologia, ajeno));

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000002 no está asignado a esta filial.", r.Error);
        Assert.Single(await db.Envios.ToListAsync()); // solo el que ya venía en camino
    }

    [Fact]
    public async Task CrearDesdeFilial_EquipoSuyoPresente_Ok()
    {
        await using var db = await SembrarAsync();
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var suyo = await EquipoAsync(db, "SN-SANTIAGO");

        var r = await EnvioService(db).CrearConEquiposAsync(Pedido(santiago, tecnologia, suyo));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Single(await db.ReservasEquipoEnvio.Where(x => x.EquipoId == suyo.EquipoId).ToListAsync());
    }

    [Fact]
    public async Task CrearDesdeTecnologia_EquipoAsignadoAOtraFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var dePuertoPlata = await EquipoAsync(db, "SN-TEC-PP");

        var r = await EnvioService(db).CrearConEquiposAsync(Pedido(tecnologia, santiago, dePuertoPlata));

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000004 está asignado a Puerto Plata. Use «Asignar a filial» en Equipos.", r.Error);
        Assert.Single(await db.Envios.ToListAsync()); // solo el que ya venía en camino
    }

    [Fact]
    public async Task CrearDesdeTecnologia_EquipoSinFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var libre = await EquipoAsync(db, "SN-TEC-LIBRE");

        var r = await EnvioService(db).CrearConEquiposAsync(Pedido(tecnologia, santiago, libre));

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000005 no está asignado a ninguna filial. Use «Asignar a filial» en Equipos.", r.Error);
    }

    [Fact]
    public async Task ActualizarEnvio_CambiaDestinoAFilialNoAsignada_Conflict()
    {
        await using var db = await SembrarAsync();
        var (santiago, puertoPlata, tecnologia) = await UbicacionesAsync(db);
        var tipoId = (await db.TiposEquipo.FirstAsync()).TipoEquipoId;
        var deSantiago = new Equipo
        {
            TipoEquipoId = tipoId, UbicacionActualId = tecnologia.UbicacionId, UbicacionAsignadaId = santiago.UbicacionId,
            Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-TEC-SANTIAGO", CodigoActivo = "10000007"
        };
        db.Equipos.Add(deSantiago);
        await db.SaveChangesAsync();
        var creado = await EnvioService(db).CrearConEquiposAsync(Pedido(tecnologia, santiago, deSantiago));
        Assert.True(creado.IsSuccess, creado.Error);

        var r = await EnvioService(db).ActualizarAsync(new ActualizarEnvioRequest
        {
            EnvioId = creado.Value!.EnvioId,
            UbicacionOrigenId = tecnologia.UbicacionId,
            UbicacionDestinoId = puertoPlata.UbicacionId,
        });

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000007 está asignado a Santiago. Use «Asignar a filial» en Equipos.", r.Error);
        var envio = await db.Envios.AsNoTracking().SingleAsync(x => x.EnvioId == creado.Value!.EnvioId);
        Assert.Equal(santiago.UbicacionId, envio.UbicacionDestinoId);
    }

    [Fact]
    public async Task Crear_EquipoDadoDeBaja_Conflict()
    {
        await using var db = await SembrarAsync();
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var baja = await EquipoAsync(db, "SN-BAJA");

        var r = await EnvioService(db).CrearConEquiposAsync(Pedido(santiago, tecnologia, baja));

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000003 está descartado.", r.Error);
    }

    [Fact]
    public async Task AgregarAEnvio_EquipoDeOtraFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var envioId = await EnvioVacioDesdeSantiagoAsync(db);
        var ajeno = await EquipoAsync(db, "SN-PP-EN-SANTIAGO");

        var r = await EnvioEquipoService(db).AgregarAsync(new AgregarEquipoEnvioRequest
        {
            EnvioId = envioId, EquipoId = ajeno.EquipoId, NumeroTicket = "7001", Observaciones = "x"
        });

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000002 no está asignado a esta filial.", r.Error);
        Assert.Empty(await db.ReservasEquipoEnvio.Where(x => x.EquipoId == ajeno.EquipoId).ToListAsync());
    }

    [Fact]
    public async Task GuardarEquipos_EquipoDadoDeBaja_Conflict()
    {
        await using var db = await SembrarAsync();
        var envioId = await EnvioVacioDesdeSantiagoAsync(db);
        var baja = await EquipoAsync(db, "SN-BAJA");

        var r = await EnvioEquipoService(db).GuardarEquiposAsync(envioId, new GuardarEquiposEnvioRequest
        {
            Agregar = [new EquipoAAgregar { EquipoId = baja.EquipoId, NumeroTicket = "7002", Observaciones = "x" }]
        });

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("El equipo 10000003 está descartado.", r.Error);
    }

    [Fact]
    public async Task ListarFilial_SoloDisponibles_SoloSuyosPresentes()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesFilialAsync(db, new ConsultarEquiposRequest { SoloDisponibles = true });

        // Fuera: el de Puerto Plata que está en su local y el suyo que viene en camino.
        Assert.Equal(["SN-SANTIAGO"], series);
    }

    [Fact]
    public async Task ListarFilial_ExcluyeDadosDeBaja()
    {
        await using var db = await SembrarAsync();

        var paraEnvio = await SeriesFilialAsync(db, new ConsultarEquiposRequest { SoloDisponibles = true });
        var lista = await SeriesFilialAsync(db, new ConsultarEquiposRequest());

        Assert.DoesNotContain("SN-BAJA", paraEnvio);
        Assert.DoesNotContain("SN-BAJA", lista);
    }

    // ---- Ayudantes

    private static CrearEnvioConEquiposRequest Pedido(Ubicacion origen, Ubicacion destino, Equipo equipo) => new()
    {
        UbicacionOrigenId = origen.UbicacionId,
        UbicacionDestinoId = destino.UbicacionId,
        Equipos = [new() { EquipoId = equipo.EquipoId, NumeroTicket = "6001" }],
    };

    private static async Task<List<string>> SeriesFilialAsync(SistemaEnviosDbContext db, ConsultarEquiposRequest request)
    {
        IUserContext u = FakeUserContext.ConRoles(UsuarioId, null, FilialSantiago, "Administrador de Filial");
        var servicio = new EquipoService(db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(), u, AlcanceDePrueba.Crear(db, u));
        var r = await servicio.ListarAsync(request);
        Assert.True(r.IsSuccess, r.Error);
        return [.. r.Value!.Items.Select(x => x.NumeroSerie!).Order()];
    }

    private static EnvioService EnvioService(SistemaEnviosDbContext db)
    {
        IUserContext u = FakeUserContext.Global(UsuarioId);
        var alcance = AlcanceDePrueba.Crear(db, u);
        return new EnvioService(new GenericRepository<Envio>(db), db, new UnitOfWork(db),
            new CrearEnvioRequestValidator(), new ActualizarEnvioRequestValidator(),
            u, alcance, new CasoEquipoService(db, new UnitOfWork(db), u, alcance), ValidadorTicketDePrueba.QueAcepta(), SemaforoDePrueba.Crear(db));
    }

    private static EnvioEquipoService EnvioEquipoService(SistemaEnviosDbContext db)
    {
        IUserContext u = FakeUserContext.Global(UsuarioId);
        var alcance = AlcanceDePrueba.Crear(db, u);
        return new EnvioEquipoService(new EnvioEquipoRepository(db), new UnitOfWork(db),
            new AgregarEquipoEnvioRequestValidator(), new ActualizarEnvioEquipoRequestValidator(),
            db, u, alcance, new CasoEquipoService(db, new UnitOfWork(db), u, alcance), ValidadorTicketDePrueba.QueAcepta());
    }

    private static Task<Equipo> EquipoAsync(SistemaEnviosDbContext db, string serie) =>
        db.Equipos.AsNoTracking().FirstAsync(x => x.NumeroSerie == serie);

    private static async Task<(Ubicacion Santiago, Ubicacion PuertoPlata, Ubicacion Tecnologia)> UbicacionesAsync(SistemaEnviosDbContext db) =>
        (await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialSantiago),
         await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialPuertoPlata),
         await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia));

    private static async Task<int> EnvioVacioDesdeSantiagoAsync(SistemaEnviosDbContext db)
    {
        var (santiago, _, tecnologia) = await UbicacionesAsync(db);
        var enFilial = await db.EstadosEnvio.FirstAsync(x => x.Codigo == EstadoEnvioCodigos.EnFilial);
        var envio = new Envio
        {
            NumeroEnvio = "ENV-VACIO", UbicacionOrigenId = santiago.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = enFilial.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        return envio.EnvioId;
    }

    /// <summary>
    /// Santiago tiene en su local uno suyo, uno de Puerto Plata y uno descartado (sin filial y
    /// sin quién lo descartó, como los de la carga inicial). En Tecnología: uno de Puerto Plata,
    /// uno sin filial y uno de Santiago que ya va en camino hacia ella.
    /// </summary>
    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "FIL-A", FilialExternaId = FilialSantiago, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var puertoPlata = new Ubicacion { Nombre = "Puerto Plata", CodigoCentro = "FIL-B", FilialExternaId = FilialPuertoPlata, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(santiago, puertoPlata, tecnologia, tipo);
        var estados = new[]
        {
            EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EnPreparacionTecnologia, EstadoEnvioCodigos.EnTransito
        }.ToDictionary(x => x, x => new EstadoEnvio { Codigo = x, Nombre = x, Activo = true });
        db.EstadosEnvio.AddRange(estados.Values);
        await db.SaveChangesAsync();

        Equipo Nuevo(string serie, string activo, Ubicacion donde, Ubicacion? asignada) => new()
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = donde.UbicacionId, UbicacionAsignadaId = asignada?.UbicacionId,
            Marca = "Dell", Modelo = "L1", NumeroSerie = serie, CodigoActivo = activo
        };

        var baja = Nuevo("SN-BAJA", "10000003", santiago, null);
        baja.EstadoInventario = EstadoInventarioEquipoEnum.DadoDeBaja;
        baja.FechaBaja = DateTime.UtcNow;
        var enCamino = Nuevo("SN-SANTIAGO-EN-CAMINO", "10000006", tecnologia, santiago);
        db.Equipos.AddRange(
            Nuevo("SN-SANTIAGO", "10000001", santiago, santiago),
            Nuevo("SN-PP-EN-SANTIAGO", "10000002", santiago, puertoPlata),
            baja,
            Nuevo("SN-TEC-PP", "10000004", tecnologia, puertoPlata),
            Nuevo("SN-TEC-LIBRE", "10000005", tecnologia, null),
            enCamino);
        await db.SaveChangesAsync();

        var viaje = new Envio
        {
            NumeroEnvio = "ENV-VIENE", UbicacionOrigenId = tecnologia.UbicacionId, UbicacionDestinoId = santiago.UbicacionId,
            EstadoEnvioId = estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaFilial,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(viaje);
        await db.SaveChangesAsync();
        db.EnvioEquipos.Add(new EnvioEquipo
        {
            EnvioId = viaje.EnvioId, EquipoId = enCamino.EquipoId, NumeroTicket = "500", UsuarioSolicitanteId = UsuarioId, Observaciones = "x"
        });
        db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
        {
            EnvioId = viaje.EnvioId, EquipoId = enCamino.EquipoId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return db;
    }
}
