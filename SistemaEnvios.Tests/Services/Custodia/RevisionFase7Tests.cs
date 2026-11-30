using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que encontró la revisión de la fase 7: un envío en camino cuyo chofer no tiene usuario (o
/// está inactivo) no tenía forma de llegar a la sede; los envíos migrados vencían y "volvían" a
/// la filial sin estar allí; y un envío que quedó en el flujo anterior no tenía salida.
/// </summary>
public sealed class RevisionFase7Tests
{
    // --- C1: Transportación recibe en la sede en nombre del chofer (RecepcionSedeService, vía
    // EnNombreDelChofer; antes era POST api/envios/{id}/entrega-en-sede) ---

    [Fact]
    public async Task EntregaEnSede_ChoferSinUsuarioEInactivo_TransportacionLaRegistra()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        e.Chofer.UsuarioId = null;
        e.Chofer.Activo = false;
        await db.SaveChangesAsync();

        var r = await EnNombreDelChoferAsync(db, Transportacion(), envio, "El chofer no tiene usuario; los equipos llegaron con él.");

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var a = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal((ResultadoAsignacionChoferEnum.Finalizada, false), (a.Resultado, a.Activa));
        Assert.NotNull(a.FechaEntregaDestino);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion);
        Assert.NotEqual(EscenarioCustodia.UsuarioChofer, evento.UsuarioId); // lo hizo Transportación, no el chofer
        Assert.Contains("Ramón Castillo", evento.Observaciones);
        Assert.Contains("no tiene usuario", evento.Observaciones);
        Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoDisponibleParaTramite).ToListAsync());
    }

    [Fact]
    public async Task EntregaEnSede_SinMotivo_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await EnNombreDelChoferAsync(db, Transportacion(), envio, " ");

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task EntregaEnSede_LaFilialNoPuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        IUserContext filial = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await EnNombreDelChoferAsync(db, filial, envio, "Sin batería.");

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task EntregaEnSede_HaciaFilial_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await db.SaveChangesAsync();

        var r = await EnNombreDelChoferAsync(db, Transportacion(), envio, "Sin batería.");

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task EntregaEnSede_SinChoferACargo_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await EnNombreDelChoferAsync(db, Transportacion(), envio, "Sin batería.");

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    private static async Task<Result<RecibirEnSedeResponse>> EnNombreDelChoferAsync(
        SistemaEnviosDbContext db, IUserContext usuario, Envio envio, string motivo) =>
        await RecepcionSedeConfirmarTests.Servicio(db, usuario: usuario).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.EnNombreDelChofer, [envio], motivo: motivo), Flota);

    // --- I1: lo que entregó la migración no "vuelve" solo a la filial ---

    [Fact]
    public async Task QrDeUnEnvioMigrado_NoVenceSolo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var ahora = new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.EntregadoPorUsuarioId = UsuarioSistema.Id; // la creó el script de migración
        a.FechaEntrega = ahora.AddHours(-48);
        await db.SaveChangesAsync();

        var r = await ProcesadorAlertasCustodiaTests.Procesador(db, new RelojDePrueba(ahora)).RevisarAsync(default);

        Assert.Equal(0, r.QrVencidos);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    // --- I2: un envío que quedó en el flujo anterior se puede corregir para migrarlo ---

    [Fact]
    public async Task FlujoAnterior_SinTransporte_SePuedeAsignarTransporteInterno()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATransportacion, conTransporte: false);

        var r = await Transportes(db).CrearAsync(new CrearTransporteRequest
        {
            EnvioId = envio.EnvioId, TipoTransporteId = e.TipoInterno.TipoTransporteId, ChoferInternoId = e.Chofer.ChoferInternoId
        });

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task FlujoAnterior_ConTransportePrivado_SePuedeCambiarAInterno_PeroNoAPrivado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATransportacion, privado: true);
        var transporte = await db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);

        var aInterno = await Transportes(db).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoInterno.TipoTransporteId, ChoferInternoId = e.Chofer.ChoferInternoId
        });
        var aPrivado = await Transportes(db).ActualizarAsync(new ActualizarTransporteRequest
        {
            TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoPrivado.TipoTransporteId,
            NombreResponsable = "R", Parentesco = "P", DocumentoResponsable = "00112345678", PlacaVehiculo = "A1"
        });

        Assert.True(aInterno.IsSuccess, aInterno.Error);
        Assert.Equal(ErrorType.Validation, aPrivado.ErrorType);
    }

    private static TransporteService Transportes(SistemaEnviosDbContext db)
    {
        // Tecnología corrige los datos: el envío con transporte privado no está al alcance de Transportación.
        IUserContext u = FakeUserContext.Global(Guid.NewGuid());
        return new TransporteService(db, new UnitOfWork(db), new CrearTransporteRequestValidator(),
            new ActualizarTransporteRequestValidator(), u, AlcanceDePrueba.Crear(db, u));
    }
}
