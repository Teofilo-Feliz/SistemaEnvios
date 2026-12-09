using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Trámite y Archivo pulsó "Entregué en Tecnología" y soporte no lo confirma: pasados
/// MIN_ALERTA_CONFIRMACION_TECNOLOGIA minutos desde la entrega, una alerta (una sola por entrega) y
/// dos avisos, a Tecnología y a Trámite, que se cierran al confirmar. El aviso de equipos con
/// problema al recibir en Tecnología es informativo: nunca queda pendiente.
/// </summary>
public sealed class AlertasEntregaTecnologiaTests
{
    private static readonly DateTime Inicio = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Celular = new("10.1.2.9", "iPhone", 18.4861m, -69.9312m);

    [Fact]
    public async Task SinConfirmar_PasadoElTiempo_AlertaATecnologiaYTramite()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var (envio, _) = await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-30));

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0), (r.AlertasTecnologiaSinConfirmar, r.Errores));
        Assert.True(r.HuboActividad);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar);
        Assert.Equal((envio.EnvioId, (Guid?)null, reloj.Ahora), (evento.EnvioId, evento.UsuarioId, evento.Fecha));
        Assert.Equal("Trámite y Archivo entregó el envío hace más de 30 min y Tecnología no lo ha confirmado.", evento.Observaciones);
        var avisos = await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar)
            .OrderBy(x => x.DestinatarioRol).ToListAsync();
        Assert.Equal([AvisosDeCustodia.DestinoTecnologia, AvisosDeCustodia.DestinoTramite], avisos.Select(x => x.DestinatarioRol));
        Assert.All(avisos, x =>
        {
            Assert.Equal("TECNOLOGIA_SIN_CONFIRMAR", x.Tipo);
            Assert.Equal((envio.EnvioId, reloj.Ahora), (x.EnvioId, x.FechaCreacion));
            Assert.Equal("Entrega en Tecnología sin confirmar", x.Titulo);
            Assert.Equal($"{Ana} entregó el envío {envio.NumeroEnvio} en Tecnología hace más de 30 min y nadie lo ha confirmado.", x.Mensaje);
        });
        // Avisar no cambia el estado ni el traslado.
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.True((await db.TrasladosTramite.SingleAsync()).Activo);
    }

    [Fact]
    public async Task SinConfirmar_EnNombreDe_DiceQuienEntrego()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var envio = await e.EnvioEnTransportacionAsync(1);
        var cuando = reloj.Ahora.AddMinutes(-45);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis, new RelojDePrueba(cuando.AddHours(-1))), envio);
        var entrega = await Tramite(db, reloj: new RelojDePrueba(cuando))
            .EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Luis salió" }, Celular);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();

        Assert.Equal(1, (await Procesador(db, reloj).RevisarAsync(default)).AlertasTecnologiaSinConfirmar);

        // Quien estuvo frente a soporte fue Ana, no Luis, que lo recogió.
        Assert.All(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).ToListAsync(),
            x => Assert.StartsWith($"{Ana} entregó el envío {envio.NumeroEnvio} en Tecnología", x.Mensaje));
    }

    [Fact]
    public async Task SinConfirmar_AntesDelTiempo_NoAlerta()
    {
        var (db, e, reloj) = await EscenarioAsync();
        await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-29));

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasTecnologiaSinConfirmar);
        Assert.False(r.HuboActividad);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar));
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar));
    }

    [Fact]
    public async Task SinConfirmar_YaAlertado_NoRepite()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var (_, lote) = await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-45));

        var primera = await Procesador(db, reloj).RevisarAsync(default);
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segunda = await Procesador(db, reloj).RevisarAsync(default);
        // Renovar el QR vencido no es otra entrega: la alerta no se repite.
        reloj.Avanzar(TimeSpan.FromHours(25));
        var renovado = await Tramite(db, reloj: reloj).RenovarEntregaAsync(lote.Token, liberar: false);
        Assert.True(renovado.IsSuccess, renovado.Error);
        Assert.NotEqual(lote.Token, renovado.Value!.Token);
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(40));
        var tercera = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0, 0), (primera.AlertasTecnologiaSinConfirmar, segunda.AlertasTecnologiaSinConfirmar, tercera.AlertasTecnologiaSinConfirmar));
        Assert.False(segunda.HuboActividad);
        Assert.Single(db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar));
        Assert.Equal(2, await db.Notificaciones.CountAsync(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar));
    }

    [Fact]
    public async Task SinConfirmar_YaRecibido_NoAlerta()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var (envio, lote) = await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-10));
        await ConfirmarAsync(db, reloj, envio, lote);

        reloj.Avanzar(TimeSpan.FromHours(2));
        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasTecnologiaSinConfirmar);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar));
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar));
    }

    [Fact]
    public async Task SinConfirmar_SinEntregaDeclarada_NoAlerta()
    {
        var (db, e, reloj) = await EscenarioAsync();
        // Recogido hace horas y sin marcar la entrega: eso es traslado demorado, no esta alerta.
        var recogido = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: new RelojDePrueba(reloj.Ahora.AddHours(-1))), recogido);
        // En ENTREGADO_TECNOLOGIA pero sin traslado (dato viejo o movido a mano): no hay entrega que medir.
        var sinTraslado = await e.EnvioEnTransportacionAsync(1);
        db.ChangeTracker.Clear();
        var movido = await db.Envios.SingleAsync(x => x.EnvioId == sinTraslado.EnvioId);
        movido.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.EntregadoATecnologia].EstadoEnvioId;
        movido.FechaModificacion = reloj.Ahora.AddHours(-3);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal(0, r.AlertasTecnologiaSinConfirmar);
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar));
    }

    [Fact]
    public async Task SinConfirmar_RespetaParametro()
    {
        var (db, e, reloj) = await EscenarioAsync();
        await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-10));
        Assert.Equal(0, (await Procesador(db, reloj).RevisarAsync(default)).AlertasTecnologiaSinConfirmar);

        db.ChangeTracker.Clear();
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia)).Valor = 10;
        await db.SaveChangesAsync();

        Assert.Equal(1, (await Procesador(db, reloj).RevisarAsync(default)).AlertasTecnologiaSinConfirmar);
        Assert.All(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).ToListAsync(),
            x => Assert.Contains("en Tecnología hace más de 10 min", x.Mensaje));
        Assert.Contains("hace más de 10 min",
            (await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.AlertaTecnologiaSinConfirmar)).Observaciones);
    }

    [Fact]
    public async Task SinConfirmar_SinParametro_Usa30Minutos()
    {
        var (db, e, reloj) = await EscenarioAsync(conParametro: false);
        await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-29));
        Assert.Equal(0, (await Procesador(db, reloj).RevisarAsync(default)).AlertasTecnologiaSinConfirmar);

        reloj.Avanzar(TimeSpan.FromMinutes(1));
        var r = await Procesador(db, reloj).RevisarAsync(default);

        Assert.Equal((1, 0), (r.AlertasTecnologiaSinConfirmar, r.Errores));
    }

    [Fact]
    public async Task AvisoSinConfirmar_SeCierraAlRecibir()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var (envio, lote) = await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-40));
        await Procesador(db, reloj).RevisarAsync(default);

        Assert.True(Assert.Single((await Campana(db, Tecnologia(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).Pendiente);
        Assert.True(Assert.Single((await Campana(db, UsuarioTramite(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).Pendiente);
        // Global lo ve una sola vez (se guarda para Tecnología y para Trámite), abierto.
        Assert.True(Assert.Single((await Campana(db, Global())).Items, x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).Pendiente);

        await ConfirmarAsync(db, reloj, envio, lote);

        Assert.DoesNotContain((await Campana(db, Tecnologia(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar);
        Assert.DoesNotContain((await Campana(db, UsuarioTramite(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar);
        var global = await Campana(db, Global(), new() { IncluirResueltas = true });
        var cerrados = global.Items.Where(x => x.Tipo == AvisosDeCustodia.TipoTecnologiaSinConfirmar).ToList();
        // Una sola vez para el Global (Configuración → Notificaciones: sin repetidos), ya cerrado.
        Assert.False(Assert.Single(cerrados).Pendiente);
        // Ya confirmado, la revisión no vuelve a alertar.
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(0, (await Procesador(db, reloj).RevisarAsync(default)).AlertasTecnologiaSinConfirmar);
    }

    [Fact]
    public async Task AvisoProblemaEnTecnologia_TramiteLoVeEnLaCampana()
    {
        var (db, e, reloj) = await EscenarioAsync();
        var envio = await ConProblemaEnTecnologiaAsync(db, e, reloj);

        // Trámite lo ve en su campana, pendiente, aunque el envío ya esté recibido.
        var aviso = Assert.Single((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items,
            x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.True(aviso.Pendiente);
        var global = await Campana(db, Global(), new() { IncluirResueltas = true }, reloj);
        Assert.True(Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).Pendiente);

        // Sigue a la vista hasta el final de la ventana.
        reloj.Avanzar(TimeSpan.FromHours(ParametrosSistemaPorOmision.HorasAvisoProblemaTecnologia));
        Assert.Contains((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
    }

    [Fact]
    public async Task AvisoProblemaEnTecnologia_PasadasLas72Horas_SeCierraSolo()
    {
        var (db, e, reloj) = await EscenarioAsync();
        await ConProblemaEnTecnologiaAsync(db, e, reloj);
        Assert.Equal(72, ParametrosSistemaPorOmision.HorasAvisoProblemaTecnologia);

        reloj.Avanzar(TimeSpan.FromHours(72) + TimeSpan.FromMinutes(1));

        Assert.DoesNotContain((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
        // Queda en la base: Global lo ve entre todas, ya sin pendiente.
        var global = await Campana(db, Global(), new() { IncluirResueltas = true }, reloj);
        Assert.False(Assert.Single(global.Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).Pendiente);
    }

    [Fact]
    public async Task AvisoProblemaEnTecnologia_SeCierraConLasHorasConfiguradas()
    {
        var (db, e, reloj) = await EscenarioAsync();
        await ConProblemaEnTecnologiaAsync(db, e, reloj);
        // Configuración → Alertas: 24 h en vez de 72.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia, 24);

        reloj.Avanzar(TimeSpan.FromHours(24));
        Assert.Contains((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.DoesNotContain((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);

        // Subirlo lo vuelve a mostrar: la ventana se mide desde que se creó, con el valor vigente.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia, 48);
        Assert.Contains((await Campana(db, UsuarioTramite(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
    }

    [Fact]
    public async Task AvisoProblemaEnTecnologia_TecnologiaNoLoVe()
    {
        var (db, e, reloj) = await EscenarioAsync();
        await ConProblemaEnTecnologiaAsync(db, e, reloj);

        Assert.DoesNotContain((await Campana(db, Tecnologia(db), reloj: reloj)).Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
        // Tampoco en el listado por rol de Tecnología.
        db.ChangeTracker.Clear();
        var u = Tecnologia(db);
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u), reloj)
            .ListarAsync(new ConsultarNotificacionesRequest { Rol = AvisosDeCustodia.DestinoTecnologia });
        Assert.True(r.IsSuccess, r.Error);
        Assert.DoesNotContain(r.Value!.Items, x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
    }

    /// <summary>Ana entrega un envío de un equipo y soporte lo confirma con el equipo dañado: aviso a Trámite.</summary>
    private static async Task<Envio> ConProblemaEnTecnologiaAsync(SistemaEnviosDbContext db, EscenarioCustodia e, RelojDePrueba reloj)
    {
        var (envio, lote) = await EntregadoATecnologiaAsync(db, e, reloj.Ahora.AddMinutes(-5));
        var linea = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).SingleAsync();
        db.ChangeTracker.Clear();
        var r = await RecepcionTramiteConfirmarTests.Servicio(db, reloj).RecibirAsync(new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.Qr,
            Token = lote.Token,
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = linea, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota." }]
                }
            ]
        }, Celular);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(reloj.Ahora, (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia)).FechaCreacion);
        return envio;
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task<(SistemaEnviosDbContext, EscenarioCustodia, RelojDePrueba)> EscenarioAsync(bool conParametro = true)
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        if (conParametro)
        {
            db.ParametrosSistema.Add(new ParametroSistema
            {
                Codigo = ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia, Valor = 30, Unidad = "minutos",
                Minimo = 5, Maximo = 120, Descripcion = ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia
            });
            await db.SaveChangesAsync();
        }
        db.ChangeTracker.Clear();
        return (db, e, new RelojDePrueba(Inicio));
    }

    /// <summary>Ana recoge un envío de un equipo y pulsa "Entregué en Tecnología" en <paramref name="cuando"/>.</summary>
    private static async Task<(Envio, EntregaTramiteResponse)> EntregadoATecnologiaAsync(
        SistemaEnviosDbContext db, EscenarioCustodia e, DateTime cuando)
    {
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: new RelojDePrueba(cuando.AddMinutes(-30))), envio);
        var lote = await EntregarAsync(db, Tramite(db, reloj: new RelojDePrueba(cuando)), envio);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        db.ChangeTracker.Clear();
        return (envio, lote);
    }

    /// <summary>Soporte confirma con el QR, todo recibido.</summary>
    private static async Task ConfirmarAsync(SistemaEnviosDbContext db, TimeProvider reloj, Envio envio, EntregaTramiteResponse lote)
    {
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
        db.ChangeTracker.Clear();
        var r = await RecepcionTramiteConfirmarTests.Servicio(db, reloj).RecibirAsync(new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.Qr,
            Token = lote.Token,
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [.. lineas.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                }
            ]
        }, Celular);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static ProcesadorAlertasCustodia Procesador(SistemaEnviosDbContext db, TimeProvider reloj) =>
        ProcesadorAlertasCustodiaTests.Procesador(db, reloj);

    private static IUserContext Global() => FakeUserContext.Global(Guid.NewGuid());

    private static IUserContext Tecnologia(SistemaEnviosDbContext db)
    {
        Perfiles(db);
        return new FakeUserContextConNombre(UsuarioSoporte, "Pedro Soporte", [RolTecnologia]);
    }

    private static IUserContext UsuarioTramite(SistemaEnviosDbContext db)
    {
        Perfiles(db);
        return new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, Ana, [RolTramite]);
    }

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(
        SistemaEnviosDbContext db, IUserContext u, ConsultarMisNotificacionesRequest? filtro = null, TimeProvider? reloj = null)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u), reloj)
            .ListarMiasAsync(filtro ?? new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }
}
