using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Guardar la edición de equipos de un envío en una sola petición. Antes la pantalla mandaba una
/// petición por equipo, en fila, cada equipo agregado consultaba GLPI por separado, y un fallo a la
/// mitad dejaba el envío guardado a medias.
/// </summary>
public sealed class GuardarEquiposEnvioTests
{
    private static readonly Guid UsuarioId = Guid.Parse("6f3a9d21-8c47-4e5b-a1d0-2b9e7c4f6a83");

    // Envío EN_FILIAL de Azua a Tecnología con A (ticket 1001) y B (1002). C y D están libres en
    // Azua. Otro envío ya estrenó el ticket 9009.

    [Fact]
    public async Task QuitaAgregaYCorrigeEnUnaSolaOperacion()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;

        var r = await Servicio(db).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Quitar = [s.FilaA],
            Actualizar = [new() { EnvioEquipoId = s.FilaB, NumeroTicket = "1003", Observaciones = "corregido" }],
            Agregar = [new() { EquipoId = s.C, NumeroTicket = "1004", Observaciones = "nuevo" }]
        });

        Assert.True(r.IsSuccess, r.Error);
        var filas = await db.EnvioEquipos.AsNoTracking().Where(x => x.EnvioId == s.EnvioId).OrderBy(x => x.EquipoId).ToListAsync();
        Assert.Equal([(s.B, "1003", "corregido"), (s.C, "1004", "nuevo")],
            filas.Select(x => (x.EquipoId, x.NumeroTicket, x.Observaciones)));
        Assert.Equal([s.B, s.C], (await db.ReservasEquipoEnvio.AsNoTracking().Where(x => x.EnvioId == s.EnvioId)
            .Select(x => x.EquipoId).ToListAsync()).Order());
    }

    [Fact]
    public async Task ElTicketDeUnEquipoQuitadoPuedePasarAOtro()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;

        // Reapuntar: la fila deja de ser de A y pasa a C con el mismo ticket.
        var r = await Servicio(db).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Quitar = [s.FilaA],
            Agregar = [new() { EquipoId = s.C, NumeroTicket = "1001", Observaciones = "x" }]
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(s.C, (await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.NumeroTicket == "1001")).EquipoId);
    }

    [Fact]
    public async Task SiUnoFallaNoSeGuardaNada()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;

        var r = await Servicio(db).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Quitar = [s.FilaA],
            Agregar =
            [
                new() { EquipoId = s.C, NumeroTicket = "1004", Observaciones = "x" },
                new() { EquipoId = s.D, NumeroTicket = "9009", Observaciones = "ticket ya usado" }
            ]
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("9009", r.Error);
        Assert.Equal([s.A, s.B], (await db.EnvioEquipos.AsNoTracking().Where(x => x.EnvioId == s.EnvioId)
            .Select(x => x.EquipoId).ToListAsync()).Order());
        Assert.False(await db.ReservasEquipoEnvio.AnyAsync(x => x.EquipoId == s.C));
    }

    [Fact]
    public async Task ConsultaGlpiParaTodosLosTicketsALaVez()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;
        var glpi = new GlpiQueCuenta(TimeSpan.FromMilliseconds(150));

        var r = await Servicio(db, glpi).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Actualizar = [new() { EnvioEquipoId = s.FilaB, NumeroTicket = "1003", Observaciones = "x" }],
            Agregar =
            [
                new() { EquipoId = s.C, NumeroTicket = "1004", Observaciones = "x" },
                new() { EquipoId = s.D, NumeroTicket = "1005", Observaciones = "x" }
            ]
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(3, glpi.Llamadas);
        Assert.Equal(3, glpi.MaximoALaVez);
    }

    [Fact]
    public async Task CorregirSoloLasObservacionesNoConsultaGlpi()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;
        var glpi = new GlpiQueCuenta(TimeSpan.Zero);

        var r = await Servicio(db, glpi).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Actualizar = [new() { EnvioEquipoId = s.FilaB, NumeroTicket = "1002", Observaciones = "otra nota" }]
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(0, glpi.Llamadas);
        Assert.Equal("otra nota", (await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == s.FilaB)).Observaciones);
    }

    [Fact]
    public async Task QuitarYVolverAAgregarElMismoEquipoLoConserva()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;

        var r = await Servicio(db).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Quitar = [s.FilaA],
            Agregar = [new() { EquipoId = s.A, NumeroTicket = "1001", Observaciones = "de nuevo" }]
        });

        Assert.True(r.IsSuccess, r.Error);
        var fila = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EquipoId == s.A);
        Assert.Equal("de nuevo", fila.Observaciones);
        Assert.True(await db.ReservasEquipoEnvio.AnyAsync(x => x.EquipoId == s.A));
    }

    [Fact]
    public async Task GlpiCaidoDejaPasarYMarcaSinValidar()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;

        var r = await Servicio(db, ValidadorTicketDePrueba.QueNoResponde()).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest
        {
            Agregar = [new() { EquipoId = s.C, NumeroTicket = "1004", Observaciones = "x" }]
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.True((await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EquipoId == s.C)).TicketSinValidar);
    }

    [Fact]
    public async Task UnEnvioQueYaSalioNoSeEdita()
    {
        var (db, s) = await SembrarAsync();
        await using var _ = db;
        var transito = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnTransito, Nombre = "En tránsito", Activo = true };
        db.EstadosEnvio.Add(transito);
        await db.SaveChangesAsync();
        (await db.Envios.SingleAsync(x => x.EnvioId == s.EnvioId)).EstadoEnvioId = transito.EstadoEnvioId;
        await db.SaveChangesAsync();

        var r = await Servicio(db).GuardarEquiposAsync(s.EnvioId, new GuardarEquiposEnvioRequest { Quitar = [s.FilaA] });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    private static EnvioEquipoService Servicio(SistemaEnviosDbContext db, IValidadorTicketGlpi? glpi = null)
    {
        IUserContext u = new FakeUserContext(UsuarioId, "1,AZUA", roles: ["Administrador de Filial"]);
        var alcance = AlcanceDePrueba.Crear(db, u);
        return new EnvioEquipoService(new EnvioEquipoRepository(db), new UnitOfWork(db),
            new AgregarEquipoEnvioRequestValidator(), new ActualizarEnvioEquipoRequestValidator(),
            db, u, alcance, new CasoEquipoService(db, new UnitOfWork(db), u, alcance),
            glpi ?? ValidadorTicketDePrueba.QueAcepta());
    }

    private sealed record Semilla(int EnvioId, int A, int B, int C, int D, int FilaA, int FilaB);

    private static async Task<(SistemaEnviosDbContext, Semilla)> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tec = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var enFilial = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        db.AddRange(azua, tec, enFilial);
        await db.SaveChangesAsync();

        Equipo Equipo(string serie) => new() { TipoEquipoId = 1, UbicacionActualId = azua.UbicacionId, UbicacionAsignadaId = azua.UbicacionId, Marca = "Dell", Modelo = "X", NumeroSerie = serie };
        var a = Equipo("SN-A"); var b = Equipo("SN-B"); var c = Equipo("SN-C"); var d = Equipo("SN-D"); var otro = Equipo("SN-OTRO");
        db.Equipos.AddRange(a, b, c, d, otro);
        Envio Envio(string numero) => new()
        {
            NumeroEnvio = numero, UbicacionOrigenId = azua.UbicacionId, UbicacionDestinoId = tec.UbicacionId,
            EstadoEnvioId = enFilial.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId
        };
        var envio = Envio("ENV-EDITAR");
        var otroEnvio = Envio("ENV-OTRO");
        db.Envios.AddRange(envio, otroEnvio);
        await db.SaveChangesAsync();

        EnvioEquipo Fila(Envio e, Equipo q, string t) => new()
        {
            EnvioId = e.EnvioId, EquipoId = q.EquipoId, NumeroTicket = t, UsuarioSolicitanteId = UsuarioId,
            Observaciones = "Equipo asociado al envío.", FechaCreacion = DateTime.UtcNow
        };
        var filaA = Fila(envio, a, "1001");
        var filaB = Fila(envio, b, "1002");
        db.EnvioEquipos.AddRange(filaA, filaB, Fila(otroEnvio, otro, "9009"));
        ReservaEquipoEnvio Reserva(Envio e, Equipo q) => new() { EquipoId = q.EquipoId, EnvioId = e.EnvioId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId };
        db.ReservasEquipoEnvio.AddRange(Reserva(envio, a), Reserva(envio, b), Reserva(otroEnvio, otro));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        return (db, new Semilla(envio.EnvioId, a.EquipoId, b.EquipoId, c.EquipoId, d.EquipoId, filaA.EnvioEquipoId, filaB.EnvioEquipoId));
    }

    /// <summary>GLPI que tarda y cuenta cuántas consultas recibe y cuántas a la vez.</summary>
    private sealed class GlpiQueCuenta(TimeSpan demora) : IValidadorTicketGlpi
    {
        private int _enCurso;
        private int _maximo;
        private int _llamadas;
        public int Llamadas => _llamadas;
        public int MaximoALaVez => _maximo;

        private async Task<Result<bool>> ResponderAsync()
        {
            Interlocked.Increment(ref _llamadas);
            var ahora = Interlocked.Increment(ref _enCurso);
            int previo;
            while ((previo = _maximo) < ahora && Interlocked.CompareExchange(ref _maximo, ahora, previo) != previo) { }
            await Task.Delay(demora);
            Interlocked.Decrement(ref _enCurso);
            return Result<bool>.Success(true);
        }

        public Task<Result<bool>> ValidarAsync(string numeroTicket, CancellationToken ct = default) => ResponderAsync();
        public Task<Result<bool>> ValidarParaEquipoAsync(string numeroTicket, string? numeroSerie, CancellationToken ct = default) => ResponderAsync();
        public Task<Result<IReadOnlySet<string>>> ValidarVariosAsync(IReadOnlyCollection<string> numerosTicket, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
