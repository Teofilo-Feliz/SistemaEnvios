using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que encontró la revisión de la fase 5: una incidencia por equipo que SQL Server rechazaba,
/// el chofer anterior que dejaba de responder antes de tiempo, avisos que volvían o que no
/// llegaban, y un equipo faltante que se volvía a pedir en el siguiente cambio de chofer.
/// </summary>
public sealed class RevisionFase5Tests
{
    // CK_Incidencias_UnSoloAlcance: una incidencia es del tramo (TransporteId) o de un equipo
    // (EnvioEquipoId), nunca de los dos. InMemory no aplica el CHECK; SQL Server sí.
    [Fact]
    public async Task ReportarFaltante_LaIncidenciaDelEquipoNoLlevaTransporte()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var equipo = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId, new ReportarIncidenciaRequest
        { Tipo = TiposIncidencia.Faltante, Descripcion = "Se cayó una caja.", EnvioEquipoIds = [equipo] }, Flota);

        var incidencias = await db.Incidencias.ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.DoesNotContain(incidencias, x => x.EnvioEquipoId != null && x.TransporteId != null);
        Assert.NotNull(incidencias.Single(x => x.EnvioEquipoId == null).TransporteId);
    }

    [Fact]
    public async Task TraspasoConFaltante_LaIncidenciaDelEquipoNoLlevaTransporte()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await ConfirmarConUnFaltanteAsync(db, ChoferJose(), cambio.Value!.TokenQr, envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.DoesNotContain(await db.Incidencias.ToListAsync(), x => x.EnvioEquipoId != null && x.TransporteId != null);
    }

    [Fact]
    public async Task CambioPendiente_ElAnteriorSigueSinFechaFin_HastaQueElNuevoConfirma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Null((await DeRamonAsync(db)).FechaFin);

        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
        var r = await Choferes(db, ChoferJose()).ConfirmarEntregaAsync(cambio.Value!.TokenQr,
            new ConfirmarEntregaRequest { EnvioEquipoIds = ids }, Flota);
        Assert.True(r.IsSuccess, r.Error);

        db.ChangeTracker.Clear();
        var deJose = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(deJose.FechaConfirmacion, (await DeRamonAsync(db)).FechaFin);
    }

    [Fact]
    public async Task ProblemaEnRuta_UnAvisoYaResueltoNoVuelveAAparecer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = "Primera goma." }, Flota);
        await Task.Delay(5);
        await Entregas(db, Transportacion()).ContinuarEnRutaAsync(envio.EnvioId, new ContinuarEnRutaRequest { Motivo = "Cambió la goma." });
        await Task.Delay(5);
        db.ChangeTracker.Clear();
        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = "Segunda goma." }, Flota);

        var aviso = Assert.Single(await CampanaAsync(db));
        Assert.Contains("Segunda goma", aviso.Mensaje);
    }

    [Fact]
    public async Task TraspasoRechazado_AvisaATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        await Task.Delay(5);

        var r = await Choferes(db, ChoferJose()).RechazarEntregaAsync(cambio.Value!.TokenQr,
            new RechazarEntregaRequest { Motivo = "No estoy en esa ruta." }, Flota);
        Assert.True(r.IsSuccess, r.Error);

        var aviso = Assert.Single(await CampanaAsync(db));
        Assert.Contains("José Encarnación", aviso.Mensaje);
        Assert.Contains("No estoy en esa ruta", aviso.Mensaje);
        Assert.Contains("Ramón Castillo", aviso.Mensaje);
    }

    [Fact]
    public async Task TraspasoConFaltante_AvisaATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        await Task.Delay(5);

        await ConfirmarConUnFaltanteAsync(db, ChoferJose(), cambio.Value!.TokenQr, envio.EnvioId);

        var aviso = Assert.Single(await CampanaAsync(db));
        Assert.Equal(AvisosDeCustodia.TipoFaltanteEnCambio, aviso.Tipo);
        Assert.Contains("Ramón Castillo", aviso.Mensaje);
    }

    [Fact]
    public async Task SegundoCambio_NoVuelveAPedirElEquipoQueYaFalta()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        await ConfirmarConUnFaltanteAsync(db, ChoferJose(), cambio.Value!.TokenQr, envio.EnvioId);
        var tercero = new ChoferInterno { NombreCompleto = "Luis Tercero", NumeroEmpleado = "EMP-4103", Activo = true, UsuarioId = Guid.NewGuid() };
        db.ChoferesInternos.Add(tercero);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var otro = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(tercero));
        Assert.True(otro.IsSuccess, otro.Error);
        var luis = new FakeUserContextConNombre(tercero.UsuarioId!.Value, "Luis Tercero", ["Chofer"]);

        var abierta = await Choferes(db, luis).AbrirEntregaAsync(otro.Value!.TokenQr, Flota, escaneado: false);
        var r = await Choferes(db, luis).ConfirmarEntregaAsync(otro.Value!.TokenQr,
            new ConfirmarEntregaRequest { EnvioEquipoIds = abierta.Value!.Equipos.Select(x => x.EnvioEquipoId).ToList() }, Flota);

        Assert.Single(abierta.Value!.Equipos);
        Assert.True(r.IsSuccess, r.Error);
        Assert.Single(await db.Incidencias.Where(x => x.EnvioEquipoId != null).ToListAsync());
    }

    private static async Task<Application.Common.Result> ConfirmarConUnFaltanteAsync(
        SistemaEnviosDbContext db, Application.Interfaces.Security.IUserContext chofer, Guid token, int envioId)
    {
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        return await Choferes(db, chofer).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = ids.SkipLast(1).ToList(),
            EnvioEquipoIdsFaltantes = ids.TakeLast(1).ToList()
        }, Flota);
    }

    private static Task<AsignacionChofer> DeRamonAsync(SistemaEnviosDbContext db) =>
        db.AsignacionesChofer.AsNoTracking().SingleAsync(x => x.ChoferInterno.NombreCompleto == "Ramón Castillo");

    private static async Task<IReadOnlyCollection<NotificacionResponse>> CampanaAsync(SistemaEnviosDbContext db)
    {
        db.ChangeTracker.Clear();
        var u = Transportacion();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!.Items;
    }
}
