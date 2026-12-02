using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// QR de un solo uso en la sede: el primer escaneo (o código escrito) de alguien de Transportación
/// toma el lote del chofer; desde ahí solo esa persona lo abre y lo confirma. Los intentos sin
/// permiso quedan registrados y no lo toman.
/// </summary>
public sealed class TomaQrSedeTests
{
    private const string RolTransportacion = "Encargado Transportación";
    private static readonly Guid UsuarioLuis = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000e2");
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);
    private static readonly DatosDispositivo Celular = new("10.9.9.9", "Chrome Android", null, null);
    private static readonly DatosDispositivo Oficina = new("10.0.0.7", "Firefox", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------ Toma

    [Fact]
    public async Task LotePorToken_PrimerEscaneo_TomaTodasLasFilasYRegistraEscaneoSede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, reloj, envios);
        reloj.Avanzar(TimeSpan.FromMinutes(5));

        var r = await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Carmen Rosario", r.Value!.EscaneadoPor);
        Assert.Equal(reloj.Ahora, r.Value.FechaEscaneo);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        db.ChangeTracker.Clear();
        var filas = await db.AsignacionesChofer.AsNoTracking().ToListAsync();
        Assert.Equal(2, filas.Count);
        Assert.All(filas, x =>
        {
            Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, x.EscaneoSedePorUsuarioId);
            Assert.Equal("Carmen Rosario", x.NombreEscaneoSede);
            Assert.Equal(reloj.Ahora, x.FechaEscaneoSede);
        });
        var eventos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoSede).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), eventos.Select(x => x.EnvioId).Order());
        Assert.All(eventos, x =>
        {
            Assert.Equal("Escaneado en la sede por Carmen Rosario.", x.Observaciones);
            Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, x.UsuarioId);
            Assert.Equal(("10.9.9.9", "Chrome Android"), (x.Ip, x.Dispositivo));
            Assert.Equal(reloj.Ahora, x.Fecha);
        });
    }

    [Fact]
    public async Task LotePorCodigo_PrimerEscaneo_Toma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Carmen(db).ObtenerLotePorCodigoAsync($"{lote.Codigo[..3]} {lote.Codigo[3..].ToLowerInvariant()}", Oficina);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Carmen Rosario", r.Value!.EscaneadoPor);
        db.ChangeTracker.Clear();
        var fila = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, fila.EscaneoSedePorUsuarioId);
        Assert.Equal("Carmen Rosario", fila.NombreEscaneoSede);
        Assert.NotNull(fila.FechaEscaneoSede);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoSede).ToListAsync());
    }

    [Fact]
    public async Task Toma_MismoUsuarioReabre_NoDuplicaEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        Assert.True((await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(3));

        // Recarga la página y luego escribe el código: sigue entrando.
        var otraVez = await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await Carmen(db, reloj).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina);

        Assert.True(otraVez.IsSuccess, otraVez.Error);
        Assert.True(porCodigo.IsSuccess, porCodigo.Error);
        Assert.Equal(Inicio, otraVez.Value!.FechaEscaneo);
        Assert.Equal("Carmen Rosario", porCodigo.Value!.EscaneadoPor);
        db.ChangeTracker.Clear();
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoSede).ToListAsync());
        Assert.Equal(Inicio, (await db.AsignacionesChofer.AsNoTracking().SingleAsync()).FechaEscaneoSede);
    }

    [Fact]
    public async Task Toma_OtroUsuario_ConflictConNombre()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var porToken = await Luis(db).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await Luis(db).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina);

        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (porToken.ErrorType, porToken.Error));
        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (porCodigo.ErrorType, porCodigo.Error));
        db.ChangeTracker.Clear();
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(),
            x => Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, x.EscaneoSedePorUsuarioId));
        Assert.Equal(2, await db.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.EscaneoSede));
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.UsuarioId == UsuarioLuis));
    }

    [Fact]
    public async Task LotePorToken_PerfilNoPermitido_RegistraNoAutorizadoYNoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        var filial = Usuario(db, EscenarioCustodia.UsuarioFilial, "Marta Filial", "Administrador de Filial");

        var porToken = await filial.ObtenerLotePorTokenAsync(lote.Token, Celular);
        var porCodigo = await filial.ObtenerLotePorCodigoAsync(lote.Codigo, Celular);

        Assert.Equal((ErrorType.Forbidden, "Solo Transportación puede recibir lo que entrega el chofer en la sede."), (porToken.ErrorType, porToken.Error));
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        db.ChangeTracker.Clear();
        var intentos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado).ToListAsync();
        // Uno por envío del lote en cada intento (token y código).
        Assert.Equal(4, intentos.Count);
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), intentos.Select(x => x.EnvioId).Distinct().Order());
        Assert.All(intentos, x =>
        {
            Assert.Equal("Intentó recibir en la sede la entrega de Ramón Castillo sin ser de Transportación.", x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioFilial, x.UsuarioId);
            Assert.Equal("10.9.9.9", x.Ip);
        });
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x => Assert.Null(x.EscaneoSedePorUsuarioId));
        // El QR sigue sirviendo para Transportación.
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
    }

    [Fact]
    public async Task LotePorToken_ChoferDelLote_RegistraNoAutorizadoYNoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        // Ramón también es de Transportación: escanea su propio QR.
        var ramon = Usuario(db, EscenarioCustodia.UsuarioChofer, "Ramón Castillo", RolTransportacion);

        var r = await ramon.ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.Equal((ErrorType.Forbidden, "No puedes confirmar una entrega tuya."), (r.ErrorType, r.Error));
        db.ChangeTracker.Clear();
        var intento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado);
        Assert.Equal("Intentó recibir su propia entrega.", intento.Observaciones);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, intento.UsuarioId);
        Assert.Null((await db.AsignacionesChofer.AsNoTracking().SingleAsync()).EscaneoSedePorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoSede));
    }

    [Fact]
    public async Task LotePorToken_Vencido_NoToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        reloj.Avanzar(TimeSpan.FromHours(24));

        var r = await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Vencido);
        Assert.Null(r.Value.EscaneadoPor);
        db.ChangeTracker.Clear();
        Assert.Null((await db.AsignacionesChofer.AsNoTracking().SingleAsync()).EscaneoSedePorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoSede));
    }

    [Fact]
    public async Task LotePorToken_Inexistente_NotFoundSinEvento()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await EntregarAsync(db, TimeProvider.System, await RecepcionSedeConfirmarTests.EnCaminoAsync(e));
        var antes = await db.EventosCustodia.CountAsync();

        var r = await Carmen(db).ObtenerLotePorTokenAsync(Guid.NewGuid(), Celular);
        var deFilial = await Usuario(db, EscenarioCustodia.UsuarioFilial, "Marta Filial", "Administrador de Filial")
            .ObtenerLotePorTokenAsync(Guid.NewGuid(), Celular);

        Assert.Equal((ErrorType.NotFound, "No hay una entrega pendiente con ese QR."), (r.ErrorType, r.Error));
        Assert.Equal(ErrorType.Forbidden, deFilial.ErrorType);
        Assert.Equal(antes, await db.EventosCustodia.CountAsync());
    }

    [Fact]
    public async Task RegistrarIntentoNoAutorizado_TokenExistente_EventoPorEnvio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        // Sin transportes.confirmar: el controlador ni llega a abrir el lote, solo pide registrarlo.
        var tramite = Usuario(db, EscenarioCustodia.UsuarioTramite, "Ana Marte", "Tramite y Archivo");

        var porToken = await tramite.RegistrarIntentoNoAutorizadoAsync(lote.Token, null, Celular);
        var porCodigo = await tramite.RegistrarIntentoNoAutorizadoAsync(null, lote.Codigo.ToLowerInvariant(), Celular);

        Assert.Equal((ErrorType.Forbidden, "Solo Transportación puede recibir lo que entrega el chofer en la sede."), (porToken.ErrorType, porToken.Error));
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        db.ChangeTracker.Clear();
        var intentos = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado).ToListAsync();
        Assert.Equal(4, intentos.Count);
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), intentos.Select(x => x.EnvioId).Distinct().Order());
        Assert.All(intentos, x =>
        {
            Assert.Equal("Intentó recibir en la sede la entrega de Ramón Castillo sin ser de Transportación.", x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioTramite, x.UsuarioId);
        });
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x => Assert.Null(x.EscaneoSedePorUsuarioId));
    }

    [Fact]
    public async Task RegistrarIntentoNoAutorizado_TokenInexistente_NoRegistra()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await EntregarAsync(db, TimeProvider.System, await RecepcionSedeConfirmarTests.EnCaminoAsync(e));
        var antes = await db.EventosCustodia.CountAsync();
        var tramite = Usuario(db, EscenarioCustodia.UsuarioTramite, "Ana Marte", "Tramite y Archivo");

        var porToken = await tramite.RegistrarIntentoNoAutorizadoAsync(Guid.NewGuid(), null, Celular);
        var porCodigo = await tramite.RegistrarIntentoNoAutorizadoAsync(null, "ZZZZZZ", Celular);
        var nada = await tramite.RegistrarIntentoNoAutorizadoAsync(null, null, Celular);

        Assert.Equal(ErrorType.Forbidden, porToken.ErrorType);
        Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
        Assert.Equal(ErrorType.Forbidden, nada.ErrorType);
        Assert.Equal(antes, await db.EventosCustodia.CountAsync());
    }

    [Fact]
    public async Task Pendientes_LoteTomado_TraeEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.True((await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Luis(db, reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var enBandeja = Assert.Single(r.Value!.PorConfirmar);
        Assert.Equal("Carmen Rosario", enBandeja.EscaneadoPor);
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
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Luis(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, [envio], token: lote.Token), Flota);

        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (r.ErrorType, r.Error));
        await SigueSinConfirmarAsync(db, e, envio);
    }

    [Fact]
    public async Task Recibir_Codigo_TomadoPorOtro_Conflict()
    {
        // Con el código la pantalla obtiene el token del lote y confirma por la vía Qr.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, TimeProvider.System, envio);
        var abierto = await Carmen(db).ObtenerLotePorCodigoAsync(lote.Codigo, Oficina);
        Assert.True(abierto.IsSuccess, abierto.Error);

        var r = await Luis(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, [envio], token: abierto.Value!.Token), Oficina);

        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (r.ErrorType, r.Error));
        await SigueSinConfirmarAsync(db, e, envio);
    }

    [Fact]
    public async Task Recibir_Pc_TomadoPorOtro_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        // Desde la bandeja, aunque pida solo uno de los envíos del lote tomado.
        var r = await Luis(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [envios[1]]), Oficina);

        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (r.ErrorType, r.Error));
        await SigueSinConfirmarAsync(db, e, envios[1]);
    }

    [Fact]
    public async Task Recibir_ElQueTomo_OkYBorraLaToma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Carmen(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envios, token: lote.Token), Flota);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x =>
        {
            Assert.Null(x.TokenEntregaSede);
            Assert.Null(x.EscaneoSedePorUsuarioId);
            Assert.Null(x.NombreEscaneoSede);
            Assert.Null(x.FechaEscaneoSede);
        });
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_UnoDeDos_LaOtraFilaQuedaSinTomaYEsperando()
    {
        // "No llegó, dejar pendiente": Carmen confirma solo uno. La toma se borra en todo el lote:
        // lo que queda vuelve a Esperando con el mismo QR y cualquiera de Transportación lo abre.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await EntregarAsync(db, TimeProvider.System, envios);
        Assert.True((await Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Carmen(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, [envios[0]], token: lote.Token), Flota);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var pendiente = await db.AsignacionesChofer.AsNoTracking().SingleAsync(x => x.EnvioId == envios[1].EnvioId);
        Assert.True(pendiente.Activa);
        Assert.Equal(lote.Token, pendiente.TokenEntregaSede);
        Assert.Equal(lote.Codigo, pendiente.CodigoEntregaSede);
        Assert.Null(pendiente.EscaneoSedePorUsuarioId);
        Assert.Null(pendiente.NombreEscaneoSede);
        Assert.Null(pendiente.FechaEscaneoSede);
        var estado = await new ChoferService(db, new UnitOfWork(db), CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(db),
                new RegistroCustodia(db), TimeProvider.System, new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator())
            .EstadoEntregaSedeAsync([envios[1].EnvioId], lote.Token);
        Assert.True(estado.IsSuccess, estado.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), estado.Value);
        // Ya no está tomado: otro de Transportación lo abre (y lo toma) sin 409.
        var deLuis = await Luis(db).ObtenerLotePorTokenAsync(lote.Token, Celular);
        Assert.True(deLuis.IsSuccess, deLuis.Error);
        Assert.Equal("Luis Peña", deLuis.Value!.EscaneadoPor);
    }

    [Fact]
    public async Task Recibir_SinToma_ComoHoy()
    {
        // Desde la PC (bandeja) sin que nadie lo haya tomado: igual que antes.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        await EntregarAsync(db, TimeProvider.System, envio);

        var r = await Luis(db).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [envio]), Oficina);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Toma_Vencida_OtroRecibePorBandeja_Ok()
    {
        // La toma, si nadie la libera, termina con la vigencia normal del código.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await EntregarAsync(db, reloj, envio);
        Assert.True((await Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromHours(24));

        // Abrirlo: vencido como siempre, sin decir quién lo tenía ni tomarlo.
        var abierto = await Luis(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular);
        var enBandeja = await Luis(db, reloj).ObtenerPendientesAsync();
        var r = await Luis(db, reloj).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Bandeja, [envio]), Oficina);

        Assert.True(abierto.IsSuccess, abierto.Error);
        Assert.True(abierto.Value!.Vencido);
        Assert.Null(abierto.Value.EscaneadoPor);
        Assert.Null(abierto.Value.FechaEscaneo);
        Assert.Null(Assert.Single(enBandeja.Value!.PorConfirmar).EscaneadoPor);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Null((await db.AsignacionesChofer.AsNoTracking().SingleAsync()).EscaneoSedePorUsuarioId);
    }

    // ---------------------------------------------------------------------------------------------

    private static async Task SigueSinConfirmarAsync(SistemaEnviosDbContext db, EscenarioCustodia e, Envio envio)
    {
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTransportacion));
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x =>
        {
            Assert.True(x.Activa);
            Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, x.EscaneoSedePorUsuarioId);
        });
    }

    /// <summary>Ramón pulsa "Entregué en la sede".</summary>
    internal static async Task<EntregaSedeResponse> EntregarAsync(SistemaEnviosDbContext db, TimeProvider reloj, params Envio[] envios)
    {
        var r = await new ChoferService(db, new UnitOfWork(db), CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(db),
                new RegistroCustodia(db), reloj, new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Flota);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    internal static RecepcionSedeService Carmen(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        RecepcionSedeConfirmarTests.Servicio(db, reloj);

    internal static RecepcionSedeService Luis(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        Usuario(db, UsuarioLuis, "Luis Peña", RolTransportacion, reloj);

    internal static RecepcionSedeService Usuario(SistemaEnviosDbContext db, Guid id, string nombre, string rol, TimeProvider? reloj = null)
    {
        const string RolTramite = "Tramite y Archivo";
        if (rol == RolTramite && !db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        IUserContext usuario = new FakeUserContextConNombre(id, nombre, [rol]);
        return RecepcionSedeConfirmarTests.Servicio(db, reloj, usuario);
    }
}
