using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Trámite y Archivo entrega en Tecnología lo que lleva encima (todo o nada), un compañero puede
/// entregar en su nombre con motivo, y cada usuario ve su historial agrupado por día en hora RD.
/// </summary>
public sealed class EntregaTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string Ana = "Ana Mercedes Peña";
    private const string Luis = "Luis Almonte";
    private const string RolGlobal = "Programador Senior";
    private static readonly Guid UsuarioGlobal = Guid.Parse("9e0b0000-0000-4000-8000-0000000000ab");
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Entregar_Lote_QuedanEntregadosATecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(2), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Servicio(db), envios);

        var r = await Servicio(db).EntregarAsync(Entrega(envios), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Entregados);
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value.NumerosEnvio);
        db.ChangeTracker.Clear();
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var historial = await db.HistorialEstadosEnvio
            .Where(x => x.EstadoEnvioId == e.Estados[EstadoEnvioCodigos.EntregadoATecnologia].EstadoEnvioId).ToListAsync();
        Assert.Equal(2, historial.Count);
        Assert.All(historial, x => Assert.Equal($"Entregado en Tecnología por {Ana} (Trámite y Archivo).", x.Observaciones));
    }

    [Fact]
    public async Task Entregar_LlenaFechaEntregaYSigueActivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 14, 0, 0));
        await RecogerAsync(db, Servicio(db, reloj: reloj), envio);
        reloj.Avanzar(TimeSpan.FromMinutes(40));

        var r = await Servicio(db, reloj: reloj).EntregarAsync(
            new EntregarTramiteRequest { EnvioIds = [envio.EnvioId], Latitud = 18.47m, Longitud = -69.89m }, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.SingleAsync();
        // Sigue activo: lo desactiva Tecnología al completar la recepción (Fase 4).
        Assert.True(traslado.Activo);
        Assert.Equal(reloj.Ahora, traslado.FechaEntrega);
        Assert.Null(traslado.EntregadoPorUsuarioId);
        Assert.Null(traslado.MotivoEntregaEnNombre);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, evento.UsuarioId);
        Assert.Equal(reloj.Ahora, evento.Fecha);
        Assert.Equal(18.47m, evento.Latitud);
        Assert.Equal(-69.89m, evento.Longitud);
        Assert.Equal("iPhone", evento.Dispositivo);
        Assert.Equal($"Entregado en Tecnología por {Ana} (Trámite y Archivo).", evento.Observaciones);
        // Ya no lo lleva encima.
        var pendientes = await Servicio(db).ObtenerPendientesAsync();
        Assert.Empty(pendientes.Value!.LlevoEncima);
    }

    [Fact]
    public async Task Entregar_AvisaATecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);

        var r = await Servicio(db).EntregarAsync(Entrega(envio), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        var aviso = await db.Notificaciones.SingleAsync();
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTecnologia, aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.DestinoTecnologia, aviso.DestinatarioRol);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        // El frontend lo distingue del aviso de los privados (mismo tipo) por este título, para
        // abrir "Recibir de Trámite" (esEntregadoPorTramite en config/vistasTecnologia.js).
        Assert.Equal("Envío entregado por Trámite y Archivo", aviso.Titulo);
        Assert.Equal($"El envío {envio.NumeroEnvio} fue entregado en Tecnología por Trámite y Archivo y espera su verificación.", aviso.Mensaje);
    }

    [Fact]
    public async Task Entregar_TrasladoDeOtro_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var mio = await e.EnvioEnTransportacionAsync(1);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), mio);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);

        // En lote con uno propio: todo o nada.
        var r = await Servicio(db).EntregarAsync(Entrega(mio, deLuis), Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.StartsWith($"El envío {deLuis.NumeroEnvio} no puede entregarse en Tecnología: lo lleva {Luis}", r.Error);
        await NadaEntregadoAsync(db, e, mio, deLuis);
    }

    [Fact]
    public async Task Entregar_YaEntregado_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);
        Assert.True((await Servicio(db).EntregarAsync(Entrega(envio), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Servicio(db).EntregarAsync(Entrega(envio), Telefono);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede entregarse en Tecnología: ya fue entregado en Tecnología.", r.Error);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
        Assert.Single(await db.Notificaciones.ToListAsync());
    }

    [Fact]
    public async Task Entregar_SinRecoger_NoDiceElNumeroFueraDeAlcance()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var enFilial = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var enTransportacion = await e.EnvioEnTransportacionAsync(1);

        var ajeno = await Servicio(db).EntregarAsync(Entrega(enFilial), Telefono);
        var sinRecoger = await Servicio(db).EntregarAsync(Entrega(enTransportacion), Telefono);

        Assert.Equal($"El envío #{enFilial.EnvioId} no puede entregarse en Tecnología: no lo llevas encima.", ajeno.Error);
        Assert.Equal($"El envío {enTransportacion.NumeroEnvio} no puede entregarse en Tecnología: no lo llevas encima.", sinRecoger.Error);
        Assert.Empty(await db.EventosCustodia.ToListAsync());
    }

    [Fact]
    public async Task Entregar_Filial_Prohibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);

        var r = await Servicio(db, rol: "Administrador de Filial").EntregarAsync(Entrega(envio), Telefono);
        var enNombre = await Servicio(db, rol: "Administrador de Filial")
            .EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Ana salió" }, Telefono);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(ErrorType.Forbidden, enNombre.ErrorType);
        await NadaEntregadoAsync(db, e, envio);
    }

    [Fact]
    public async Task Global_RecogeYEntrega()
    {
        // El superadministrador puede hacer de todo en el sistema, también el tramo de Trámite.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var admin = Guid.NewGuid();

        await RecogerAsync(db, Servicio(db, usuario: admin, rol: "Programador Senior"), envio);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var r = await Servicio(db, usuario: admin, rol: "Programador Senior").EntregarAsync(Entrega(envio), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal(admin, (await db.TrasladosTramite.SingleAsync()).UsuarioId);
    }

    [Fact]
    public async Task EnNombre_LlenaQuienYMotivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 14, 0, 0));
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj), envio);
        reloj.Avanzar(TimeSpan.FromHours(1));

        var r = await Servicio(db, reloj: reloj).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "  Luis salió a una diligencia  " }, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Equal(EscenarioCustodia.UsuarioOtroTramite, traslado.UsuarioId);
        Assert.Equal(reloj.Ahora, traslado.FechaEntrega);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, traslado.EntregadoPorUsuarioId);
        Assert.Equal("Luis salió a una diligencia", traslado.MotivoEntregaEnNombre);
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var texto = $"Entregado en Tecnología por {Ana} en nombre de {Luis}: Luis salió a una diligencia";
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite);
        Assert.Equal(texto, evento.Observaciones);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, evento.UsuarioId);
        var historial = await db.HistorialEstadosEnvio
            .SingleAsync(x => x.EstadoEnvioId == e.Estados[EstadoEnvioCodigos.EntregadoATecnologia].EstadoEnvioId);
        Assert.Equal(texto, historial.Observaciones);
        Assert.Equal(AvisosDeCustodia.TipoDisponibleParaTecnologia, (await db.Notificaciones.SingleAsync()).Tipo);
    }

    [Fact]
    public async Task EnNombre_TrasladoPropio_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db), envio);

        var r = await Servicio(db).EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Prueba" }, Telefono);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Usa «Entregué en Tecnología» para tus propios envíos.", r.Error);
        await NadaEntregadoAsync(db, e, envio);
    }

    [Fact]
    public async Task EnNombre_SinMotivo_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);

        var r = await Servicio(db).EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "   " }, Telefono);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        await NadaEntregadoAsync(db, e, envio);
    }

    [Fact]
    public async Task Historial_AgrupaPorDiaHoraRD()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var primero = await e.EnvioEnTransportacionAsync(2);
        var segundo = await e.EnvioEnTransportacionAsync(1);
        // 02:00 UTC del 27 = 22:00 del 26 en RD.
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 2, 0, 0));
        await RecogerAsync(db, Servicio(db, reloj: reloj), primero);
        // 05:00 UTC del 27 = 01:00 del 27 en RD.
        reloj.Avanzar(TimeSpan.FromHours(3));
        Assert.True((await Servicio(db, reloj: reloj).EntregarAsync(Entrega(primero), Telefono)).IsSuccess);
        // 03:30 UTC del 28 = 23:30 del 27 en RD.
        reloj.Avanzar(TimeSpan.FromHours(22.5));
        await RecogerAsync(db, Servicio(db, reloj: reloj), segundo);
        db.ChangeTracker.Clear();

        var r = await Servicio(db, reloj: reloj).ObtenerHistorialAsync(new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 27));

        Assert.True(r.IsSuccess, r.Error);
        var dias = r.Value!.Dias;
        Assert.Equal([new DateOnly(2026, 11, 27), new DateOnly(2026, 11, 26)], dias.Select(x => x.Fecha));
        Assert.Equal([(segundo.NumeroEnvio, "RECOGIDO"), (primero.NumeroEnvio, "ENTREGADO")],
            dias[0].Movimientos.Select(x => (x.NumeroEnvio, x.Accion)));
        var recogido = Assert.Single(dias[1].Movimientos);
        Assert.Equal((primero.NumeroEnvio, "RECOGIDO", 2, e.Filial.Nombre), (recogido.NumeroEnvio, recogido.Accion, recogido.Equipos, recogido.Filial));
        Assert.Equal(new DateTime(2026, 11, 27, 2, 0, 0), recogido.Fecha);

        // Fuera del rango no aparece nada; sin fechas, los últimos 7 días en hora RD (hoy es el 27).
        var soloEl26 = await Servicio(db, reloj: reloj).ObtenerHistorialAsync(new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26));
        Assert.Equal([new DateOnly(2026, 11, 26)], soloEl26.Value!.Dias.Select(x => x.Fecha));
        var porDefecto = await Servicio(db, reloj: reloj).ObtenerHistorialAsync(null, null);
        Assert.Equal(3, porDefecto.Value!.Dias.Sum(x => x.Movimientos.Count));
    }

    [Fact]
    public async Task Historial_SinFechas_UsaLosDiasConfigurados()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        // 14:00 UTC del 25 = 10:00 del 25 en RD.
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 25, 14, 0, 0));
        await RecogerAsync(db, Servicio(db, reloj: reloj), envio);
        reloj.Avanzar(TimeSpan.FromDays(2)); // hoy es el 27
        db.ChangeTracker.Clear();

        // Sin el parámetro, 7 días: se ve.
        Assert.Single((await Servicio(db, reloj: reloj).ObtenerHistorialAsync(null, null)).Value!.Dias);
        // Configuración → Límites de operación: 2 días (26 y 27), ya no.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto, 2);
        Assert.Empty((await Servicio(db, reloj: reloj).ObtenerHistorialAsync(null, null)).Value!.Dias);
        // 3 días (25 a 27): otra vez.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto, 3);
        Assert.Single((await Servicio(db, reloj: reloj).ObtenerHistorialAsync(null, null)).Value!.Dias);
    }

    [Fact]
    public async Task Historial_SoloDelUsuario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        var otroDeLuis = await e.EnvioEnTransportacionAsync(1);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 14, 0, 0));
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj), deLuis, otroDeLuis);
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.True((await Servicio(db, reloj: reloj)
            .EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono)).IsSuccess);
        db.ChangeTracker.Clear();
        var hoy = new DateOnly(2026, 11, 27);

        var deAna = await Servicio(db, reloj: reloj).ObtenerHistorialAsync(hoy, hoy);
        var historialLuis = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj).ObtenerHistorialAsync(hoy, hoy);

        // Ana solo entregó en nombre de Luis; Luis ve lo que recogió, no la entrega que hizo otro.
        Assert.Equal([(deLuis.NumeroEnvio, "ENTREGADO_EN_NOMBRE")],
            deAna.Value!.Dias.SelectMany(x => x.Movimientos).Select(x => (x.NumeroEnvio, x.Accion)));
        Assert.Equal([(deLuis.NumeroEnvio, "RECOGIDO"), (otroDeLuis.NumeroEnvio, "RECOGIDO")],
            historialLuis.Value!.Dias.SelectMany(x => x.Movimientos).Select(x => (x.NumeroEnvio, x.Accion)).Order());
    }

    [Fact]
    public async Task Historial_RangoInvertido_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).ObtenerHistorialAsync(new DateOnly(2026, 11, 27), new DateOnly(2026, 11, 20));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    private static async Task NadaEntregadoAsync(SistemaEnviosDbContext db, EscenarioCustodia e, params Envio[] envios)
    {
        db.ChangeTracker.Clear();
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.All(await db.TrasladosTramite.ToListAsync(), x =>
        {
            Assert.True(x.Activo);
            Assert.Null(x.FechaEntrega);
            Assert.Null(x.EntregadoPorUsuarioId);
        });
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
        Assert.Empty(await db.Notificaciones.ToListAsync());
    }

    private static EntregarTramiteRequest Entrega(params Envio[] envios) => new() { EnvioIds = [.. envios.Select(x => x.EnvioId)] };

    private static async Task RecogerAsync(SistemaEnviosDbContext db, TramiteService servicio, params Envio[] envios)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
        {
            var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        }
        var r = await servicio.RecogerAsync(new RecogerRequest { Envios = lista }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Global supervisa: sin elegir a nadie ve lo de todos —con quién lo hizo—; eligiendo a uno, lo
    /// de ese. No su propio historial, que no tiene.
    /// </summary>
    [Fact]
    public async Task Historial_Global_VeElDeTodosYFiltraPorUsuario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        var deAna = await e.EnvioEnTransportacionAsync(1);
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 14, 0, 0));
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj: reloj), deLuis);
        await RecogerAsync(db, Servicio(db, reloj: reloj), deAna);
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.True((await Servicio(db, reloj: reloj)
            .EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono)).IsSuccess);
        db.ChangeTracker.Clear();
        var hoy = new DateOnly(2026, 11, 27);
        var global = Servicio(db, UsuarioGlobal, "Superadmin", RolGlobal, reloj);

        var todos = await global.ObtenerHistorialAsync(hoy, hoy);
        var soloLuis = await global.ObtenerHistorialAsync(hoy, hoy, EscenarioCustodia.UsuarioOtroTramite);

        Assert.True(todos.IsSuccess, todos.Error);
        Assert.Equal(
            [(deLuis.NumeroEnvio, "ENTREGADO_EN_NOMBRE", Ana), (deLuis.NumeroEnvio, "RECOGIDO", Luis), (deAna.NumeroEnvio, "RECOGIDO", Ana)],
            todos.Value!.Dias.SelectMany(x => x.Movimientos).Select(x => (x.NumeroEnvio, x.Accion, x.Usuario)).Order());
        Assert.Equal([(deLuis.NumeroEnvio, "RECOGIDO", Luis)],
            soloLuis.Value!.Dias.SelectMany(x => x.Movimientos).Select(x => (x.NumeroEnvio, x.Accion, x.Usuario)));
    }

    [Fact]
    public async Task Historial_TramitePideOtroUsuario_Prohibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).ObtenerHistorialAsync(null, null, EscenarioCustodia.UsuarioOtroTramite);
        var propio = await Servicio(db).ObtenerHistorialAsync(null, null, EscenarioCustodia.UsuarioTramite);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.True(propio.IsSuccess, propio.Error);
    }

    [Fact]
    public async Task UsuariosDelHistorial_SoloGlobal_YConQuienesRecogieron()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await RecogerAsync(db, Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis), await e.EnvioEnTransportacionAsync(1));
        await RecogerAsync(db, Servicio(db), await e.EnvioEnTransportacionAsync(1));
        await RecogerAsync(db, Servicio(db), await e.EnvioEnTransportacionAsync(1));

        var global = await Servicio(db, UsuarioGlobal, "Superadmin", RolGlobal).ListarUsuariosDelHistorialAsync();
        var tramite = await Servicio(db).ListarUsuariosDelHistorialAsync();

        Assert.Equal([(EscenarioCustodia.UsuarioTramite, Ana), (EscenarioCustodia.UsuarioOtroTramite, Luis)],
            global.Value!.Select(x => (x.UsuarioId, x.Nombre)));
        Assert.Equal(ErrorType.Forbidden, tramite.ErrorType);
    }

    private static TramiteService Servicio(
        SistemaEnviosDbContext db, Guid? usuario = null, string nombre = Ana, string rol = RolTramite, TimeProvider? reloj = null)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(usuario ?? EscenarioCustodia.UsuarioTramite, nombre, [rol]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }
}
