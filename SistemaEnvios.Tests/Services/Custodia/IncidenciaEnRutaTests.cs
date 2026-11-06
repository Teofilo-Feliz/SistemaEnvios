using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Algo pasa en el camino. El chofer solo avisa (no elige a otro chofer); Transportación decide:
/// sigue el mismo chofer o se lo pasa a otro. Transportación también puede registrar la incidencia
/// si el chofer la avisó por teléfono.
/// </summary>
public sealed class IncidenciaEnRutaTests
{
    [Fact]
    public async Task Reportar_Averia_PasaAIncidenciaYCreaIncidenciaGeneral()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia), Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencia = await db.Incidencias.SingleAsync();
        Assert.Equal(TiposIncidencia.Averia, incidencia.Tipo);
        Assert.Equal("Se pinchó una goma en Bonao.", incidencia.Descripcion);
        Assert.NotNull(incidencia.TransporteId);
        Assert.Null(incidencia.EnvioEquipoId);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, incidencia.UsuarioCreacionId);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.True(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, asignacion.Resultado);
        Assert.Equal(incidencia.IncidenciaId, asignacion.IncidenciaId);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.IncidenciaEnRuta);
        Assert.Equal(18.4861m, evento.Latitud);
    }

    [Fact]
    public async Task Reportar_Faltante_CreaUnaIncidenciaPorEquipo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var equipo = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            Reporte(TiposIncidencia.Faltante, equipo), Flota);

        Assert.True(r.IsSuccess, r.Error);
        var incidencias = await db.Incidencias.OrderBy(x => x.IncidenciaId).ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.Null(incidencias[0].EnvioEquipoId);
        Assert.Equal(equipo, incidencias[1].EnvioEquipoId);
        Assert.All(incidencias, x => Assert.Equal(TiposIncidencia.Faltante, x.Tipo));
    }

    [Theory]
    [InlineData("FALTANTE", "Se cayó una caja.", "Indica qué equipos")]
    [InlineData("INVENTADO", "x", "Seleccione el tipo")]
    [InlineData("AVERIA", "  ", "Describe")]
    public async Task Reportar_DatosInvalidos_Validacion(string tipo, string descripcion, string error)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = tipo, Descripcion = descripcion }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Contains(error, r.Error);
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    [Fact]
    public async Task Reportar_EquipoDeOtroEnvio_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var otro = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var ajeno = await db.EnvioEquipos.Where(x => x.EnvioId == otro.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            Reporte(TiposIncidencia.Dano, ajeno), Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.PendienteRecepcionFilial)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTransportacion)]
    [InlineData(EstadoEnvioCodigos.IncidenciaEnTransportacion)]
    public async Task Reportar_EnvioQueNoEstaEnTransito_Conflicto(string estado)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, estado);

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia), Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(estado, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Reportar_EnvioDeOtroChofer_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Choferes(db, ChoferJose()).ReportarIncidenciaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia), Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    [Fact]
    public async Task Reportar_NotificaATransportacion_YSeCierraAlResolver()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia), Flota);

        var aviso = Assert.Single((await CampanaAsync(db)).Items);
        Assert.Equal(AvisosDeCustodia.TipoIncidenciaEnRuta, aviso.Tipo);
        Assert.Contains("Ramón Castillo", aviso.Mensaje);
        Assert.Contains("Se pinchó una goma", aviso.Mensaje);

        var sigue = await Entregas(db, Transportacion()).ContinuarEnRutaAsync(envio.EnvioId,
            new ContinuarEnRutaRequest { Motivo = "Cambió la goma y sigue." });
        Assert.True(sigue.IsSuccess, sigue.Error);
        Assert.Empty((await CampanaAsync(db)).Items);
    }

    [Fact]
    public async Task Transportacion_RegistraLaIncidencia_SinCambiarDeChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).ReportarIncidenciaEnRutaAsync(envio.EnvioId, Reporte(TiposIncidencia.Salud));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.ChoferInternoId);
        Assert.Equal(TiposIncidencia.Salud, (await db.Incidencias.SingleAsync()).Tipo);
    }

    [Fact]
    public async Task Transportacion_Reporta_PorLaFilial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var filial = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Entregas(db, filial).ReportarIncidenciaEnRutaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia));

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task Transportacion_Reporta_EnvioSinChofer_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Entregas(db, Transportacion()).ReportarIncidenciaEnRutaAsync(envio.EnvioId, Reporte(TiposIncidencia.Averia));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    private static ReportarIncidenciaRequest Reporte(string tipo, params int[] equipos) => new()
    {
        Tipo = tipo,
        Descripcion = "Se pinchó una goma en Bonao.",
        EnvioEquipoIds = equipos,
        Latitud = 18.4861m,
        Longitud = -69.9312m
    };

    private static async Task<PaginaResponse<NotificacionResponse>> CampanaAsync(SistemaEnvios.Infrastructure.Persistence.SistemaEnviosDbContext db)
    {
        db.ChangeTracker.Clear();
        var u = Transportacion();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }
}
