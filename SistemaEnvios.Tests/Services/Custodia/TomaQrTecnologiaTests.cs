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
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// QR de un solo uso en Tecnología: el primer escaneo (o código escrito) de alguien de Tecnología
/// toma el lote que muestra Trámite y Archivo; desde ahí solo esa persona lo abre y lo confirma.
/// Los intentos sin permiso (perfil equivocado, quien entregó, quien vio el código) quedan
/// registrados y no lo toman.
/// </summary>
public sealed class TomaQrTecnologiaTests
{
    internal const string Pedro = "Pedro Soporte";
    internal const string Marta = "Marta Soporte";
    internal const string RolGlobal = "Programador Senior";
    internal const string NombreSuper = "Super Admin";
    internal static readonly Guid UsuarioMarta = Guid.Parse("7ec07ec0-0000-4000-8000-0000000000e3");
    internal static readonly Guid SuperAdmin = Guid.Parse("5a5a5a5a-0000-4000-8000-0000000000ae");
    private static readonly DatosDispositivo Celular = new("10.9.9.9", "Chrome Android", null, null);
    private static readonly DatosDispositivo Oficina = new("10.0.0.7", "Firefox", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);
    private const string SinSerDeTecnologia = $"Intentó recibir en Tecnología la entrega de {Ana} sin ser de Tecnología.";

    // ------------------------------------------------------------------ Toma

    [Fact]
    public async Task LotePorToken_PrimerEscaneo_TomaTodasLasFilasYRegistraEscaneoTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        reloj.Avanzar(TimeSpan.FromMinutes(5));

        var r = await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Pedro, r.Value!.EscaneadoPor);
        Assert.Equal(reloj.Ahora, r.Value.FechaEscaneo);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        db.ChangeTracker.Clear();
        var filas = await db.TrasladosTramite.AsNoTracking().ToListAsync();
        Assert.Equal(2, filas.Count);
        Assert.All(filas, x =>
        {
            Assert.Equal(UsuarioSoporte, x.EscaneoEntregaPorUsuarioId);
            Assert.Equal(Pedro, x.NombreEscaneoEntrega);
            Assert.Equal(reloj.Ahora, x.FechaEscaneoEntrega);
        });
        var eventos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), eventos.Select(x => x.EnvioId).Order());
        Assert.All(eventos, x =>
        {
            Assert.Equal($"Escaneado en Tecnología por {Pedro}.", x.Observaciones);
            Assert.Equal(UsuarioSoporte, x.UsuarioId);
            Assert.Equal(("10.9.9.9", "Chrome Android"), (x.Ip, x.Dispositivo));
            Assert.Equal(reloj.Ahora, x.Fecha);
        });
    }

    [Fact]
    public async Task LotePorCodigo_PrimerEscaneo_Toma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (_, lote) = await LoteAsync(db, e, TimeProvider.System, 1);

        var r = await PedroTec(db).ObtenerLotePorCodigoAsync($"{lote.Codigo[..3]} {lote.Codigo[3..].ToLowerInvariant()}", Oficina);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(Pedro, r.Value!.EscaneadoPor);
        Assert.Equal(lote.Token, r.Value.Token);
        db.ChangeTracker.Clear();
        var fila = await db.TrasladosTramite.AsNoTracking().SingleAsync();
        Assert.Equal(UsuarioSoporte, fila.EscaneoEntregaPorUsuarioId);
        Assert.Equal(Pedro, fila.NombreEscaneoEntrega);
        Assert.NotNull(fila.FechaEscaneoEntrega);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia).ToListAsync());
    }

    [Fact]
    public async Task Toma_MismoUsuarioReabre_NoDuplicaEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(3));

        // Recarga la página y luego escribe el código: sigue entrando.
        var otraVez = await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await PedroTec(db, reloj).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina);

        Assert.True(otraVez.IsSuccess, otraVez.Error);
        Assert.True(porCodigo.IsSuccess, porCodigo.Error);
        Assert.Equal(Inicio, otraVez.Value!.FechaEscaneo);
        Assert.Equal(Pedro, porCodigo.Value!.EscaneadoPor);
        db.ChangeTracker.Clear();
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia).ToListAsync());
        Assert.Equal(Inicio, (await db.TrasladosTramite.AsNoTracking().SingleAsync()).FechaEscaneoEntrega);
    }

    [Fact]
    public async Task Toma_OtroUsuario_ConflictConNombre()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (_, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var porToken = await MartaTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await MartaTec(db).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina);

        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (porToken.ErrorType, porToken.Error));
        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (porCodigo.ErrorType, porCodigo.Error));
        db.ChangeTracker.Clear();
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x => Assert.Equal(UsuarioSoporte, x.EscaneoEntregaPorUsuarioId));
        Assert.Equal(2, await db.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia));
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.UsuarioId == UsuarioMarta));
    }

    [Fact]
    public async Task LotePorToken_PerfilNoPermitido_RegistraNoAutorizadoYNoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        var transportacion = Usuario(db, EscenarioCustodia.UsuarioFilial, "Carmen Rosario", "Encargado Transportación");

        var porToken = await transportacion.ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await transportacion.ObtenerLotePorCodigoAsync(lote.Codigo, Celular);

        Assert.Equal((ErrorType.Forbidden, "Solo Tecnología puede recibir lo que entrega Trámite y Archivo."), (porToken.ErrorType, porToken.Error));
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        db.ChangeTracker.Clear();
        var intentos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado).ToListAsync();
        // Uno por envío del lote en cada intento (token y código).
        Assert.Equal(4, intentos.Count);
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), intentos.Select(x => x.EnvioId).Distinct().Order());
        Assert.All(intentos, x =>
        {
            Assert.Equal(SinSerDeTecnologia, x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioFilial, x.UsuarioId);
            Assert.Equal("10.9.9.9", x.Ip);
        });
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x => Assert.Null(x.EscaneoEntregaPorUsuarioId));
        // El QR sigue sirviendo para Tecnología.
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
    }

    [Fact]
    public async Task LotePorToken_QuienEntrego_RegistraNoAutorizadoYNoToma()
    {
        // Luis recogió; Ana entregó en su nombre. Ana también tiene un usuario de Tecnología.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var lote = await EnNombreAsync(db, e);
        var ana = Usuario(db, EscenarioCustodia.UsuarioTramite, Ana, RolTecnologia);

        var r = await ana.ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.Equal((ErrorType.Forbidden, "No puedes confirmar una entrega tuya."), (r.ErrorType, r.Error));
        await IntentoPropioSinTomaAsync(db, EscenarioCustodia.UsuarioTramite, "Intentó recibir su propia entrega.");
    }

    [Fact]
    public async Task LotePorToken_DuenoDelTraslado_RegistraNoAutorizadoYNoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var lote = await EnNombreAsync(db, e);
        var luis = Usuario(db, EscenarioCustodia.UsuarioOtroTramite, Luis, RolTecnologia);

        var r = await luis.ObtenerLotePorCodigoAsync(lote.Codigo, Celular);

        Assert.Equal((ErrorType.Forbidden, "No puedes confirmar una entrega tuya."), (r.ErrorType, r.Error));
        await IntentoPropioSinTomaAsync(db, EscenarioCustodia.UsuarioOtroTramite, "Intentó recibir su propia entrega.");
    }

    [Fact]
    public async Task LotePorCodigo_SuperadminQueLoGenero_RegistraNoAutorizadoYNoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        // El superadministrador pide el código de una entrega ajena (queda CODIGO_REGENERADO).
        var visto = await SuperTramite(db, reloj).RenovarEntregaAsync(lote.Token, liberar: false);
        Assert.True(visto.IsSuccess, visto.Error);
        db.ChangeTracker.Clear();

        var r = await SuperTecnologia(db, reloj).ObtenerLotePorCodigoAsync(visto.Value!.Codigo, Celular);

        Assert.Equal((ErrorType.Forbidden, "No puedes confirmar un código que mostraste o generaste tú."), (r.ErrorType, r.Error));
        await IntentoPropioSinTomaAsync(db, SuperAdmin, "Intentó recibir con un código que generó.");
    }

    [Fact]
    public async Task LotePorToken_Vencido_NoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var r = await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Vencido);
        Assert.Null(r.Value.EscaneadoPor);
        db.ChangeTracker.Clear();
        Assert.Null((await db.TrasladosTramite.AsNoTracking().SingleAsync()).EscaneoEntregaPorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia));
    }

    [Fact]
    public async Task Toma_Vencida_SeIgnoraAlAbrirYEnLaBandeja()
    {
        // La toma, si nadie la libera, termina con la vigencia normal del código.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var abierto = await MartaTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var enBandeja = await MartaTec(db, reloj).ObtenerPendientesAsync();

        Assert.True(abierto.IsSuccess, abierto.Error);
        Assert.True(abierto.Value!.Vencido);
        Assert.Null(abierto.Value.EscaneadoPor);
        Assert.Null(abierto.Value.FechaEscaneo);
        Assert.Null(Assert.Single(enBandeja.Value!.PorConfirmar).EscaneadoPor);
    }

    [Fact]
    public async Task LotePorToken_Inexistente_NotFoundSinEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await LoteAsync(db, e, TimeProvider.System, 1);
        var antes = await db.EventosCustodia.CountAsync();

        var r = await PedroTec(db).ObtenerLotePorTokenAsync(Guid.NewGuid(), Celular);
        var deTransportacion = await Usuario(db, EscenarioCustodia.UsuarioFilial, "Carmen Rosario", "Encargado Transportación")
            .ObtenerLotePorTokenAsync(Guid.NewGuid(), Celular);

        Assert.Equal((ErrorType.NotFound, "No hay ninguna entrega por confirmar con ese código."), (r.ErrorType, r.Error));
        Assert.Equal(ErrorType.Forbidden, deTransportacion.ErrorType);
        Assert.Equal(antes, await db.EventosCustodia.CountAsync());
    }

    [Fact]
    public async Task RegistrarIntentoNoAutorizado_TokenExistente_EventoPorEnvio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        // Sin recepciones.gestionar: el controlador ni llega a abrir el lote, solo pide registrarlo.
        var chofer = Usuario(db, EscenarioCustodia.UsuarioChofer, "Ramón Castillo", "Chofer");

        var porToken = await chofer.RegistrarIntentoNoAutorizadoAsync(lote.Token, null, Celular);
        var porCodigo = await chofer.RegistrarIntentoNoAutorizadoAsync(null, lote.Codigo.ToLowerInvariant(), Celular);
        var inexistente = await chofer.RegistrarIntentoNoAutorizadoAsync(Guid.NewGuid(), null, Celular);
        var nada = await chofer.RegistrarIntentoNoAutorizadoAsync(null, null, Celular);

        Assert.Equal((ErrorType.Forbidden, "Solo Tecnología puede recibir lo que entrega Trámite y Archivo."), (porToken.ErrorType, porToken.Error));
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        Assert.Equal(ErrorType.Forbidden, inexistente.ErrorType);
        Assert.Equal(ErrorType.Forbidden, nada.ErrorType);
        db.ChangeTracker.Clear();
        var intentos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado).ToListAsync();
        Assert.Equal(4, intentos.Count);
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), intentos.Select(x => x.EnvioId).Distinct().Order());
        Assert.All(intentos, x =>
        {
            Assert.Equal(SinSerDeTecnologia, x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioChofer, x.UsuarioId);
        });
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x => Assert.Null(x.EscaneoEntregaPorUsuarioId));
    }

    [Fact]
    public async Task Pendientes_LoteTomado_TraeEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await MartaTec(db, reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var enBandeja = Assert.Single(r.Value!.PorConfirmar);
        Assert.Equal(Pedro, enBandeja.EscaneadoPor);
        Assert.Equal(Inicio.AddMinutes(2), enBandeja.FechaEscaneo);
        // La bandeja sigue sin dar el código.
        Assert.Null(enBandeja.Token);
        Assert.Null(enBandeja.Codigo);
    }

    // ------------------------------------------------------------------ Recibir solo del que tomó

    [Fact]
    public async Task Recibir_Qr_TomadoPorOtro_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 1);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await MartaTec(db).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: lote.Token), Celular);

        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (r.ErrorType, r.Error));
        await SigueSinConfirmarAsync(db, e, envios[0]);
    }

    [Fact]
    public async Task Recibir_Codigo_TomadoPorOtro_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        Assert.True((await PedroTec(db).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina)).IsSuccess);

        var r = await MartaTec(db).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envios[1]], codigo: lote.Codigo), Oficina);

        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (r.ErrorType, r.Error));
        await SigueSinConfirmarAsync(db, e, envios[1]);
    }

    [Fact]
    public async Task Recibir_ElQueTomo_OkYBorraLaToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await PedroTec(db).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x =>
        {
            Assert.Null(x.TokenEntrega);
            Assert.Null(x.CodigoEntrega);
            Assert.Null(x.EscaneoEntregaPorUsuarioId);
            Assert.Null(x.NombreEscaneoEntrega);
            Assert.Null(x.FechaEscaneoEntrega);
        });
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_UnoDeDos_LaOtraFilaQuedaSinTomaYEsperando()
    {
        // Pedro confirma solo uno del lote (el otro no llegó). La toma se borra en todo el lote:
        // lo que queda vuelve a Esperando con el mismo QR y cualquiera de Tecnología lo abre.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 2);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await PedroTec(db).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envios[0]], token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var pendiente = await db.TrasladosTramite.AsNoTracking().SingleAsync(x => x.EnvioId == envios[1].EnvioId && x.Activo);
        Assert.Equal(lote.Token, pendiente.TokenEntrega);
        Assert.Equal(lote.Codigo, pendiente.CodigoEntrega);
        Assert.Null(pendiente.EscaneoEntregaPorUsuarioId);
        Assert.Null(pendiente.NombreEscaneoEntrega);
        Assert.Null(pendiente.FechaEscaneoEntrega);
        var estado = await Tramite(db).EstadoEntregaAsync([envios[1].EnvioId], lote.Token);
        Assert.True(estado.IsSuccess, estado.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), estado.Value);
        // Ya no está tomado: otra persona de Tecnología lo abre (y lo toma) sin 409.
        var deMarta = await MartaTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular);
        Assert.True(deMarta.IsSuccess, deMarta.Error);
        Assert.Equal(Marta, deMarta.Value!.EscaneadoPor);
    }

    [Fact]
    public async Task Recibir_SinQr_HuerfanoNoCambia()
    {
        // Sin traslado activo no hay QR que tomar: desde la PC con motivo, como siempre.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (_, lote) = await LoteAsync(db, e, TimeProvider.System, 1);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        var huerfano = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);

        var r = await MartaTec(db).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [huerfano], motivo: "Quedó sin traslado."), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(huerfano)).EstadoEnvio.Codigo);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task SigueSinConfirmarAsync(SistemaEnviosDbContext db, EscenarioCustodia e, Envio envio)
    {
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite));
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x =>
        {
            Assert.True(x.Activo);
            Assert.Equal(UsuarioSoporte, x.EscaneoEntregaPorUsuarioId);
        });
    }

    /// <summary>El intento queda registrado (uno, con su descripción) y el lote sigue sin tomar.</summary>
    private static async Task IntentoPropioSinTomaAsync(SistemaEnviosDbContext db, Guid usuarioId, string descripcion)
    {
        db.ChangeTracker.Clear();
        var intento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado);
        Assert.Equal(descripcion, intento.Observaciones);
        Assert.Equal(usuarioId, intento.UsuarioId);
        Assert.Equal("10.9.9.9", intento.Ip);
        Assert.Null((await db.TrasladosTramite.AsNoTracking().SingleAsync()).EscaneoEntregaPorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia));
    }

    /// <summary>Ana recoge y entrega en Tecnología los envíos indicados (un lote).</summary>
    internal static async Task<(Envio[] Envios, EntregaTramiteResponse Lote)> LoteAsync(
        SistemaEnviosDbContext db, EscenarioCustodia e, TimeProvider reloj, int cuantos)
    {
        var envios = new Envio[cuantos];
        for (var i = 0; i < cuantos; i++) envios[i] = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, reloj: reloj), envios);
        return (envios, await EntregarAsync(db, Tramite(db, reloj: reloj), envios));
    }

    /// <summary>Luis recoge; Ana entrega en su nombre (un lote de uno).</summary>
    internal static async Task<EntregaTramiteResponse> EnNombreAsync(SistemaEnviosDbContext db, EscenarioCustodia e, TimeProvider? reloj = null)
    {
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj), envio);
        var r = await Tramite(db, reloj: reloj).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Luis salió" }, Celular);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        return r.Value!;
    }

    internal static RecepcionTramiteService PedroTec(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        RecepcionTramiteConfirmarTests.Servicio(db, reloj);

    internal static RecepcionTramiteService MartaTec(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        Usuario(db, UsuarioMarta, Marta, RolTecnologia, reloj);

    internal static RecepcionTramiteService Usuario(SistemaEnviosDbContext db, Guid id, string nombre, string rol, TimeProvider? reloj = null)
    {
        IUserContext usuario = new FakeUserContextConNombre(id, nombre, [rol]);
        return RecepcionTramiteConfirmarTests.Servicio(db, reloj, usuario);
    }

    /// <summary>El superadministrador del lado de Trámite (ve lotes y renueva).</summary>
    internal static TramiteService SuperTramite(SistemaEnviosDbContext db, TimeProvider? reloj = null)
    {
        Perfiles(db);
        var contexto = new FakeUserContextConNombre(SuperAdmin, NombreSuper, [RolGlobal]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    /// <summary>El mismo superadministrador, del lado de Tecnología.</summary>
    internal static RecepcionTramiteService SuperTecnologia(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        Usuario(db, SuperAdmin, NombreSuper, RolGlobal, reloj);
}
