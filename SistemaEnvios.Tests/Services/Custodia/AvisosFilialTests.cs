using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La vuelta a la filial avisa al momento, como la entrega en la sede:
/// - el chofer marca "Entregué en la filial" → la filial de destino lo ve en su campana (antes solo
///   se enteraba por la alerta de demora, a las HORAS_ALERTA_RECEPCION_FILIAL);
/// - la filial recibe con equipos con problema → Transportación (el tramo del chofer) y Tecnología
///   (el caso del equipo sigue abierto) lo ven, como el problema al recibir en la sede.
/// </summary>
public sealed class AvisosFilialTests
{
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4539m, -70.7369m);
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000e1");

    [Fact]
    public async Task EntregaFilial_AvisaAlMomentoALaFilial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        var r = await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoPorRecibirEnFilial);
        Assert.Equal(AvisosDeCustodia.DestinoFilial, aviso.DestinatarioRol);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal("Entrega del chofer por recibir", aviso.Titulo);
        Assert.Contains("Ramón Castillo", aviso.Mensaje);
        Assert.Contains(envio.NumeroEnvio, aviso.Mensaje);
        var campana = await Campana(db, Filial());
        Assert.Equal(AvisosDeCustodia.TipoPorRecibirEnFilial, Assert.Single(campana.Items).Tipo);
    }

    [Fact]
    public async Task EntregaFilial_OtraFilialNoLoVe()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);

        var otra = FakeUserContext.ConRoles(Guid.NewGuid(), "Administrador de Filial", 9999, "Administrador de Filial");

        Assert.Empty((await Campana(db, otra)).Items);
    }

    [Fact]
    public async Task EntregaFilial_ElAvisoSeCierraAlRecibir()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);
        Assert.Single((await Campana(db, Filial())).Items);

        var r = await RecibirAsync(db, envio, EstadoRecepcionEquipoEnum.Verificado);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty((await Campana(db, Filial())).Items);
    }

    /// <summary>
    /// Transportación deshizo la entrega y el chofer la vuelve a marcar: queda un solo aviso a la
    /// vista, el nuevo. El viejo no revive aunque el envío vuelva a PENDIENTE_RECEPCION_FILIAL.
    /// </summary>
    [Fact]
    public async Task EntregaFilial_DeshechaYMarcadaOtraVez_UnSoloAvisoALaVista()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);
        await Task.Delay(5);
        var deshecha = await EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(UsuarioTransportacion))
            .DeshacerEntregaEnFilialAsync(envio.EnvioId, new MotivoRequest { Motivo = "La marcó antes de llegar." });
        Assert.True(deshecha.IsSuccess, deshecha.Error);
        Assert.Empty((await Campana(db, Filial())).Items);
        await Task.Delay(5);

        var otra = await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);

        Assert.True(otra.IsSuccess, otra.Error);
        Assert.Single((await Campana(db, Filial())).Items);
    }

    [Fact]
    public async Task RecepcionFilialConIncidencia_AvisaATransportacionYATecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await Chofer(db).EntregarEnFilialAsync(envio.EnvioId, new UbicacionChoferRequest(), Flota);

        var r = await RecibirAsync(db, envio, EstadoRecepcionEquipoEnum.VerificadoConIncidencia);

        Assert.True(r.IsSuccess, r.Error);
        var avisos = await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial).ToListAsync();
        Assert.Equal([AvisosDeCustodia.DestinoTecnologia, AvisosDeCustodia.DestinoTransportacion],
            avisos.Select(x => x.DestinatarioRol).Order());
        Assert.All(avisos, x => Assert.Equal("Equipos con problema al recibir en la filial", x.Titulo));
        Assert.All(avisos, x => Assert.Contains(envio.NumeroEnvio, x.Mensaje));
        Assert.All(avisos, x => Assert.Contains("1 equipo con incidencia", x.Mensaje));
        Assert.Contains((await Campana(db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial);
        Assert.Contains((await Campana(db, Tecnologia(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial);
        // El superadministrador lo ve una sola vez.
        Assert.Single((await Campana(db, FakeUserContext.Global(UsuarioTransportacion))).Items,
            x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial);
    }

    [Fact]
    public async Task RecepcionFilialConforme_NoAvisaProblema()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAFilialAsync(e);

        var r = await RecibirAsync(db, envio, EstadoRecepcionEquipoEnum.Verificado);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial));
    }

    /// <summary>
    /// El envío ya terminó (RECIBIDO_FILIAL_INCIDENCIA) y ningún trabajo lo cierra: queda a la vista
    /// por la misma ventana que el problema al recibir en Tecnología (HORAS_AVISO_PROBLEMA_TECNOLOGIA).
    /// </summary>
    [Fact]
    public async Task RecepcionFilialConIncidencia_ElAvisoSeCierraPorTiempo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EnCaminoAFilialAsync(e);
        await RecibirAsync(db, envio, EstadoRecepcionEquipoEnum.VerificadoConIncidencia);
        foreach (var n in db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial))
            n.FechaCreacion = DateTime.UtcNow.AddDays(-30);
        await db.SaveChangesAsync();

        Assert.DoesNotContain((await Campana(db, Transportacion())).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<Envio> EnCaminoAFilialAsync(EscenarioCustodia e)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial, equipos: 1, chofer: e.Chofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static async Task<Result> RecibirAsync(SistemaEnviosDbContext db, Envio envio, EstadoRecepcionEquipoEnum estado)
    {
        var u = FakeUserContext.Global(EscenarioCustodia.UsuarioFilial);
        var servicio = new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
        var creada = await servicio.CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        Assert.True(creada.IsSuccess, creada.Error);
        foreach (var id in await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync())
        {
            var v = await servicio.VerificarEquipoAsync(new VerificarEquipoRequest
            {
                RecepcionId = creada.Value, EnvioEquipoId = id, Estado = estado,
                Observaciones = estado == EstadoRecepcionEquipoEnum.Verificado ? null : "Llegó con la pantalla rota."
            });
            Assert.True(v.IsSuccess, v.Error);
        }
        return await servicio.CompletarAsync(creada.Value);
    }

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(SistemaEnviosDbContext db, IUserContext u)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static IUserContext Tecnologia(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == "Soporte Técnico"))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = "Soporte Técnico", Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), "Soporte Técnico", 1, "Soporte Técnico");
    }

    private static ChoferService Chofer(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
