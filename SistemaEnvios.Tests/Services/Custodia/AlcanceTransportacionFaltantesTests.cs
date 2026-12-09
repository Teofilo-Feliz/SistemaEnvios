using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.DTOs.Incidencias;
using SistemaEnvios.Application.Validators.Incidencias;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Incidencias;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Cuando Trámite recoge con faltantes, Transportación —que tenía los equipos— necesita seguir el
/// envío hasta que Tecnología lo reciba: lo ve (solo lectura) y su aviso sigue abierto hasta
/// entonces. Lo mismo el aviso a Trámite de que Tecnología recibe sin él. Y el aviso a Trámite de
/// "por recoger" deja de serlo en cuanto Tecnología abre la recepción de respaldo.
/// </summary>
public sealed class AlcanceTransportacionFaltantesTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string RolTransportacion = "Encargado de Transportacion";
    private const string RolTecnologia = "Soporte Técnico";
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Transportacion_VeEnvioConFaltanteDeRecogida()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var conFaltante = await EnvioConFaltanteEntregadoAsync(db, e);
        // Otro entregado a Tecnología sin faltantes: no es asunto de Transportación.
        var sinFaltante = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, sinFaltante, faltaElPrimero: false);
        await EntregarAsync(db, sinFaltante);
        var alcance = AlcanceDePrueba.Crear(db, Transportacion(db));

        var visibles = await (await alcance.FiltrarAsync(db.Envios.AsNoTracking())).Select(x => x.EnvioId).ToListAsync();

        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(conFaltante)).EstadoEnvio.Codigo);
        Assert.Equal([conFaltante.EnvioId], visibles);
        Assert.True((await alcance.VerificarAsync(conFaltante.EnvioId)).IsSuccess);
        Assert.True((await alcance.VerificarAsync(sinFaltante.EnvioId)).IsFailure);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTecnologia)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia)]
    public async Task Transportacion_DejaDeVerloAlRecibirTecnologia(string final)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnvioConFaltanteEntregadoAsync(db, e);
        await CambiarEstadoAsync(db, e, envio, final);
        var alcance = AlcanceDePrueba.Crear(db, Transportacion(db));

        Assert.Empty(await (await alcance.FiltrarAsync(db.Envios.AsNoTracking())).ToListAsync());
        Assert.True((await alcance.VerificarAsync(envio.EnvioId)).IsFailure);
    }

    [Fact]
    public async Task AvisoFaltanteEnRecogida_SeCierraAlRecibirTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnvioConFaltanteEntregadoAsync(db, e);

        var abierto = await Campana(db, Transportacion(db));
        Assert.Equal(AvisosDeCustodia.TipoFaltanteEnRecogida, Assert.Single(abierto.Items).Tipo);

        await CambiarEstadoAsync(db, e, envio, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);

        Assert.Empty((await Campana(db, Transportacion(db))).Items);
    }

    [Fact]
    public async Task AvisoRecepcionSinTramite_SeCierraAlRecibirTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        Assert.True((await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);

        var abierto = await Campana(db, Tramite(db));
        Assert.Equal(AvisosDeCustodia.TipoRecepcionSinTramite, Assert.Single(abierto.Items).Tipo);

        await CambiarEstadoAsync(db, e, envio, EstadoEnvioCodigos.RecibidoPorTecnologia);

        Assert.Empty((await Campana(db, Tramite(db))).Items);
    }

    [Fact]
    public async Task AvisoDisponibleParaTramite_SeCierraConRecepcionDeRespaldo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(envio, DateTime.UtcNow));
        await db.SaveChangesAsync();
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTramite, Assert.Single((await Campana(db, Tramite(db))).Items).Tipo);

        Assert.True((await Recepciones(db).CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);

        // El envío sigue en RECIBIDO_TRANSPORTACION, pero ya no está por recoger: solo queda el
        // aviso de que Tecnología lo recibe sin Trámite.
        Assert.Equal([AvisosDeCustodia.TipoRecepcionSinTramite], (await Campana(db, Tramite(db))).Items.Select(x => x.Tipo));
    }

    [Fact]
    public async Task Transportacion_NoCambiaEstadoDeEnvioConFaltante()
    {
        // Lo ve, pero no es de su tramo: un cambio a mano no le corresponde.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, envio, faltaElPrimero: true);
        var u = Transportacion(db);
        var servicio = new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));

        var r = await servicio.CambiarAsync(new CambiarEstadoEnvioRequest
        { EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[EstadoEnvioCodigos.EntregadoATecnologia].EstadoEnvioId });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Transportacion_NoRegistraIncidenciaEnEnvioConFaltante()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnvioConFaltanteEntregadoAsync(db, e);
        var antes = await db.Incidencias.CountAsync();
        var u = Transportacion(db);
        var servicio = new IncidenciaService(db, new UnitOfWork(db), new CrearIncidenciaRequestValidator(), u, AlcanceDePrueba.Crear(db, u));

        var r = await servicio.RegistrarAsync(new CrearIncidenciaRequest { EnvioId = envio.EnvioId, Descripcion = "Revisión de Transportación." });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(antes, await db.Incidencias.CountAsync());
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>Trámite lo recoge con el primer equipo faltante y lo entrega a Tecnología.</summary>
    private static async Task<Envio> EnvioConFaltanteEntregadoAsync(SistemaEnviosDbContext db, EscenarioCustodia e)
    {
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, envio, faltaElPrimero: true);
        await EntregarAsync(db, envio);
        return envio;
    }

    private static async Task CambiarEstadoAsync(SistemaEnviosDbContext db, EscenarioCustodia e, Envio envio, string codigo)
    {
        db.ChangeTracker.Clear();
        var recargado = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[codigo].EstadoEnvioId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static async Task RecogerAsync(SistemaEnviosDbContext db, Envio envio, bool faltaElPrimero)
    {
        var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        var request = new RecogerRequest
        {
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [.. equipos.Select((x, i) => faltaElPrimero && i == 0
                        ? new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No está" }
                        : new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                }
            ]
        };
        var r = await TramiteServicio(db).RecogerAsync(request, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static async Task EntregarAsync(SistemaEnviosDbContext db, Envio envio)
    {
        var r = await TramiteServicio(db).EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(SistemaEnviosDbContext db, IUserContext u)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static void Mapear(SistemaEnviosDbContext db, string rol, PerfilAlcance perfil)
    {
        if (db.PerfilesPorPosicion.Any(x => x.Posicion == rol)) return;
        db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = rol, Perfil = (byte)perfil });
        db.SaveChanges();
    }

    private static IUserContext Transportacion(SistemaEnviosDbContext db)
    {
        Mapear(db, RolTransportacion, PerfilAlcance.Transportacion);
        return FakeUserContext.ConRoles(Guid.NewGuid(), RolTransportacion, 1, RolTransportacion);
    }

    private static IUserContext Tramite(SistemaEnviosDbContext db)
    {
        Mapear(db, RolTramite, PerfilAlcance.TramiteArchivo);
        return FakeUserContext.ConRoles(EscenarioCustodia.UsuarioTramite, "Auxiliar de Archivo", EscenarioCustodia.FilialExternaId, RolTramite);
    }

    private static TramiteService TramiteServicio(SistemaEnviosDbContext db)
    {
        Mapear(db, RolTramite, PerfilAlcance.TramiteArchivo);
        var contexto = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, "Ana Mercedes Peña", [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        Mapear(db, RolTecnologia, PerfilAlcance.Tecnologia);
        IUserContext u = FakeUserContext.ConRoles(Guid.NewGuid(), RolTecnologia, 1, RolTecnologia);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }
}
