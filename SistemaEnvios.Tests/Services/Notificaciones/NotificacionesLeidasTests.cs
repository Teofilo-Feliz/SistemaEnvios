using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Notificaciones;

/// <summary>
/// Campana: el aviso que el usuario abre deja de salir en SU campana (no en la de los demás). En
/// "Ver todas" sigue, marcado como leído. Lo que cada perfil ve, el dedupe del Global y las reglas
/// que resuelven los avisos no cambian.
/// </summary>
public sealed class NotificacionesLeidasTests
{
    private const string Tecnologia = AvisosDeCustodia.DestinoTecnologia;
    private const string Transportacion = AvisosDeCustodia.DestinoTransportacion;
    private const string Tramite = AvisosDeCustodia.DestinoTramite;

    private static readonly DateTime Ahora = new(2026, 12, 9, 14, 0, 0, DateTimeKind.Utc);
    private static readonly ConsultarMisNotificacionesRequest Campana = new() { OcultarLeidas = true };

    [Fact]
    public async Task MarcarLeida_laQuitaSoloDeLaCampanaDeEseUsuario()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        var aviso = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite);
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);
        var otro = Perfil(db, PerfilAlcance.TramiteArchivo);
        var global = FakeUserContext.Global(Guid.NewGuid());

        var r = await Servicio(db, yo).MarcarLeidaAsync(aviso.NotificacionId);

        Assert.True(r.IsSuccess, r.Error);
        var mia = await ListarAsync(db, yo, Campana);
        Assert.Empty(mia.Items);
        Assert.Equal(0, mia.TotalItems);
        // Otro usuario del mismo perfil y el Global la siguen viendo.
        Assert.Equal(aviso.NotificacionId, Assert.Single((await ListarAsync(db, otro, Campana)).Items).NotificacionId);
        Assert.Equal(aviso.NotificacionId, Assert.Single((await ListarAsync(db, global, Campana)).Items).NotificacionId);
    }

    [Fact]
    public async Task SinOcultarLeidas_laTraeMarcadaComoLeida()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        var leida = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora);
        var sinLeer = Avisar(db, envio, AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Ahora.AddMinutes(1));
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);
        var otro = Perfil(db, PerfilAlcance.TramiteArchivo);
        Assert.True((await Servicio(db, yo).MarcarLeidaAsync(leida.NotificacionId)).IsSuccess);

        // "Ver todas" no manda ocultarLeidas: siguen las dos, cada una dice si la leí.
        var todas = await ListarAsync(db, yo, new ConsultarMisNotificacionesRequest());

        Assert.Equal(2, todas.TotalItems);
        Assert.True(todas.Items.Single(x => x.NotificacionId == leida.NotificacionId).Leida);
        Assert.False(todas.Items.Single(x => x.NotificacionId == sinLeer.NotificacionId).Leida);
        // Para otro usuario ninguna está leída.
        Assert.All((await ListarAsync(db, otro, new ConsultarMisNotificacionesRequest())).Items, x => Assert.False(x.Leida));
        // Y en la campana solo queda la que no leí.
        var campana = await ListarAsync(db, yo, Campana);
        Assert.Equal(sinLeer.NotificacionId, Assert.Single(campana.Items).NotificacionId);
        Assert.Equal(1, campana.TotalItems);
    }

    [Fact]
    public async Task MarcarLeida_avisoFueraDeSuCampana_noEncontradoYNoGuarda()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnEsperaDeTecnologia);
        var deTecnologia = Avisar(db, envio, AvisosDeCustodia.TipoDisponibleParaTecnologia, Tecnologia);
        var tramite = Perfil(db, PerfilAlcance.TramiteArchivo);

        var ajeno = await Servicio(db, tramite).MarcarLeidaAsync(deTecnologia.NotificacionId);
        var inexistente = await Servicio(db, tramite).MarcarLeidaAsync(999_999);

        Assert.Equal(ErrorType.NotFound, ajeno.ErrorType);
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
        Assert.Empty(db.NotificacionesLeidas);
    }

    [Fact]
    public async Task MarcarLeida_dosVeces_esIdempotente()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        var aviso = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite);
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);

        var primera = await Servicio(db, yo).MarcarLeidaAsync(aviso.NotificacionId);
        db.ChangeTracker.Clear();
        var segunda = await Servicio(db, yo).MarcarLeidaAsync(aviso.NotificacionId);

        Assert.True(primera.IsSuccess, primera.Error);
        Assert.True(segunda.IsSuccess, segunda.Error);
        var fila = Assert.Single(db.NotificacionesLeidas);
        Assert.Equal((yo.UserId!.Value, aviso.NotificacionId), (fila.UsuarioId, fila.NotificacionId));
    }

    [Fact]
    public async Task MarcarTodas_soloLasPendientesNoLeidasDeSuCampana()
    {
        var (db, e) = await EscenarioAsync();
        var porRecoger = await e.EnvioEnTransportacionAsync();
        var recogido = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        var pendiente1 = Avisar(db, porRecoger, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora);
        var pendiente2 = Avisar(db, porRecoger, AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Ahora.AddMinutes(1));
        var yaLeida = Avisar(db, porRecoger, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora.AddMinutes(2));
        // Resuelta (Trámite ya lo recogió): no está en la campana, no se marca.
        var resuelta = Avisar(db, recogido, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora);
        // De otra área: no es de su campana.
        var ajena = Avisar(db, porRecoger, AvisosDeCustodia.TipoFaltanteEnRecogida, Transportacion, Ahora);
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);
        var otro = Perfil(db, PerfilAlcance.TramiteArchivo);
        Assert.True((await Servicio(db, yo).MarcarLeidaAsync(yaLeida.NotificacionId)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Servicio(db, yo).MarcarTodasLeidasAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Cantidad);
        var mias = db.NotificacionesLeidas.Where(x => x.UsuarioId == yo.UserId).Select(x => x.NotificacionId).ToList();
        Assert.Equal(new[] { pendiente1.NotificacionId, pendiente2.NotificacionId, yaLeida.NotificacionId }.Order(), mias.Order());
        Assert.DoesNotContain(resuelta.NotificacionId, mias);
        Assert.DoesNotContain(ajena.NotificacionId, mias);
        Assert.Empty((await ListarAsync(db, yo, Campana)).Items);
        // El otro usuario no se entera.
        Assert.Equal(3, (await ListarAsync(db, otro, Campana)).TotalItems);

        // Otra vez, sin nada nuevo: cero.
        db.ChangeTracker.Clear();
        var otraVez = await Servicio(db, yo).MarcarTodasLeidasAsync();
        Assert.Equal(0, otraVez.Value!.Cantidad);
    }

    [Fact]
    public async Task MarcarTodas_conHastaId_noMarcaLoQueLlegoDespues()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        var vista = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora);
        // Llegó después de la última carga de la campana: el usuario todavía no la vio.
        var recien = Avisar(db, envio, AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Ahora.AddMinutes(1));
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);

        var r = await Servicio(db, yo).MarcarTodasLeidasAsync(hastaId: vista.NotificacionId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(1, r.Value!.Cantidad);
        Assert.Equal(recien.NotificacionId, Assert.Single((await ListarAsync(db, yo, Campana)).Items).NotificacionId);
    }

    /// <summary>
    /// La campana del Global sin leídas (dedupe + Pendientes + SinLeer, la misma consulta que usan
    /// "mias" con ocultarLeidas y "Marcar todas") se traduce a SQL Server sin evaluar en el cliente.
    /// Sin conexión: ToQueryString solo arma el SQL.
    /// </summary>
    [Fact]
    public void CampanaSinLeer_seTraduceASqlServer()
    {
        using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer("Server=nadie;Database=nada;Trusted_Connection=True").Options);
        var global = FakeUserContext.Global(Guid.NewGuid());
        // Sin alcance: el perfil se pasa directo (resolverlo consultaría la base).
        var servicio = new NotificacionService(db, global, alcance: null!);

        var sql = servicio.CampanaSinLeer(PerfilAlcance.Global, global.UserId!.Value, Ahora, DateOnly.FromDateTime(Ahora), hastaId: 50)
            .OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.NotificacionId)
            .Skip(10).Take(10)
            .ToQueryString();

        Assert.Contains("NotificacionesLeidas", sql);
        Assert.Contains("OFFSET", sql);
    }

    [Fact]
    public async Task Global_dedupeIntacto_yMarcarLaFilaMostradaQuitaElEvento()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        // Un evento guardado para tres áreas (el de origen y dos copias).
        var filas = new[] { Tramite, Tecnologia, Transportacion }
            .Select(rol => Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, rol)).ToList();
        var global = FakeUserContext.Global(Guid.NewGuid());
        var tramite = Perfil(db, PerfilAlcance.TramiteArchivo);

        var antes = await ListarAsync(db, global, Campana);
        var mostrada = Assert.Single(antes.Items);
        Assert.Equal(1, antes.TotalItems);
        Assert.Equal(filas[0].NotificacionId, mostrada.NotificacionId);

        Assert.True((await Servicio(db, global).MarcarLeidaAsync(mostrada.NotificacionId)).IsSuccess);

        var despues = await ListarAsync(db, global, Campana);
        Assert.Empty(despues.Items);
        Assert.Equal(0, despues.TotalItems);
        // En "Ver todas" sigue una sola vez, leída.
        Assert.True(Assert.Single((await ListarAsync(db, global, new ConsultarMisNotificacionesRequest())).Items).Leida);
        // Las copias ocultas por el dedupe no son de su campana.
        Assert.Equal(ErrorType.NotFound, (await Servicio(db, global).MarcarLeidaAsync(filas[1].NotificacionId)).ErrorType);
        // Trámite, dueño de la fila, la sigue viendo.
        Assert.Single((await ListarAsync(db, tramite, Campana)).Items);
    }

    [Fact]
    public async Task Global_marcarTodas_unaFilaPorEvento()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        foreach (var rol in new[] { Tramite, Tecnologia, Transportacion })
            Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, rol);
        var global = FakeUserContext.Global(Guid.NewGuid());

        var r = await Servicio(db, global).MarcarTodasLeidasAsync();

        Assert.Equal(1, r.Value!.Cantidad);
        Assert.Empty((await ListarAsync(db, global, Campana)).Items);
    }

    [Fact]
    public async Task ResueltaSinLeer_igualSaleDeLaCampana()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite);
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);
        Assert.Single((await ListarAsync(db, yo, Campana)).Items);

        // Trámite lo recoge: el aviso se resuelve aunque nadie lo haya abierto.
        db.ChangeTracker.Clear();
        db.Envios.Single(x => x.EnvioId == envio.EnvioId).EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTramiteArchivo].EstadoEnvioId;
        await db.SaveChangesAsync();

        Assert.Empty((await ListarAsync(db, yo, Campana)).Items);
        Assert.Empty(db.NotificacionesLeidas);
    }

    [Fact]
    public async Task Campana_delMasNuevoAlMasViejo()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        // Se guardan desordenadas; dos comparten fecha (un lote): entre ellas, el id mayor primero.
        var vieja = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora.AddHours(-3));
        var nueva = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite, Ahora);
        var media = Avisar(db, envio, AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Ahora.AddHours(-1));
        var mismaFecha = Avisar(db, envio, AvisosDeCustodia.TipoDisponibleParaTramite, Tramite, Ahora);
        var yo = Perfil(db, PerfilAlcance.TramiteArchivo);

        var campana = await ListarAsync(db, yo, Campana);

        Assert.Equal(
            [mismaFecha.NotificacionId, nueva.NotificacionId, media.NotificacionId, vieja.NotificacionId],
            campana.Items.Select(x => x.NotificacionId));
    }

    [Fact]
    public async Task SinUsuario_noPuedeMarcar()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync();
        var aviso = Avisar(db, envio, AvisosDeCustodia.TipoSinRecoger, Tramite);
        var sinId = FakeUserContext.Global(null);

        Assert.Equal(ErrorType.Unauthorized, (await Servicio(db, sinId).MarcarLeidaAsync(aviso.NotificacionId)).ErrorType);
        Assert.Equal(ErrorType.Unauthorized, (await Servicio(db, sinId).MarcarTodasLeidasAsync()).ErrorType);
        Assert.Empty(db.NotificacionesLeidas);
    }

    // ───────────── Ayudas ─────────────

    private static async Task<(SistemaEnviosDbContext Db, EscenarioCustodia E)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        return (db, await EscenarioCustodia.CrearAsync(db));
    }

    private static Notificacion Avisar(SistemaEnviosDbContext db, Envio envio, string tipo, string rol, DateTime? fecha = null)
    {
        var aviso = new Notificacion
        {
            EnvioId = envio.EnvioId, Tipo = tipo, Titulo = tipo, Mensaje = tipo, DestinatarioRol = rol, FechaCreacion = fecha ?? Ahora
        };
        db.Notificaciones.Add(aviso);
        db.SaveChanges();
        return aviso;
    }

    private static NotificacionService Servicio(SistemaEnviosDbContext db, IUserContext u) =>
        new(db, u, AlcanceDePrueba.Crear(db, u));

    private static async Task<PaginaResponse<NotificacionResponse>> ListarAsync(
        SistemaEnviosDbContext db, IUserContext u, ConsultarMisNotificacionesRequest filtro)
    {
        db.ChangeTracker.Clear();
        var r = await Servicio(db, u).ListarMiasAsync(filtro);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    /// <summary>Un usuario del perfil, con su posición mapeada (la filial, la del escenario).</summary>
    private static IUserContext Perfil(SistemaEnviosDbContext db, PerfilAlcance perfil)
    {
        var posicion = $"Prueba {perfil}";
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == posicion))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = posicion, Perfil = (byte)perfil });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), posicion, EscenarioCustodia.FilialExternaId, posicion);
    }
}
