using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;
using static SistemaEnvios.Tests.Services.Custodia.TomaQrTecnologiaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que ve Trámite y Archivo mientras muestra el QR en Tecnología (estado del sondeo y su lista
/// de pendientes), y generar otro código cuando Tecnología ya lo tomó.
/// </summary>
public sealed class EstadoQrTecnologiaTests
{
    private static readonly DatosDispositivo Celular = new("10.9.9.9", "Chrome Android", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------ Estado

    [Fact]
    public async Task Estado_SinToma_Esperando()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, _) = await LoteAsync(db, e, TimeProvider.System, 2);

        var r = await Tramite(db).EstadoEntregaAsync([.. envios.Select(x => x.EnvioId)]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), r.Value);
    }

    [Fact]
    public async Task Estado_Tomado_EscaneadoConNombreYHora()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        reloj.Avanzar(TimeSpan.FromMinutes(4));
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Tramite(db, reloj: reloj).EstadoEntregaAsync([envios[0].EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Escaneado, Pedro, Inicio.AddMinutes(4), null, null), r.Value);
    }

    [Fact]
    public async Task Estado_Vencido_Vencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, _) = await LoteAsync(db, e, reloj, 1);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var r = await Tramite(db, reloj: reloj).EstadoEntregaAsync([envios[0].EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Vencido, null, null, null, null), r.Value);
    }

    [Fact]
    public async Task Estado_TomadoYVencido_Vencido()
    {
        // La toma termina con la vigencia del código.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var r = await Tramite(db, reloj: reloj).EstadoEntregaAsync([envios[0].EnvioId]);

        Assert.Equal(EstadoEntregaQrEnum.Vencido, r.Value!.Estado);
        Assert.Null(r.Value.EscaneadoPor);
    }

    [Fact]
    public async Task Estado_Confirmado_ConfirmadoPorYFecha()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(7));
        var recibido = await PedroTec(db, reloj).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: lote.Token), Celular);
        Assert.True(recibido.IsSuccess, recibido.Error);
        db.ChangeTracker.Clear();

        var r = await Tramite(db, reloj: reloj).EstadoEntregaAsync([.. envios.Select(x => x.EnvioId)]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Confirmado, null, null, Pedro, Inicio.AddMinutes(7)), r.Value);
    }

    [Fact]
    public async Task Estado_OtroUsuarioDeTramite_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, _) = await LoteAsync(db, e, TimeProvider.System, 1);

        var deLuis = await Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis).EstadoEntregaAsync([envios[0].EnvioId]);
        var inexistente = await Tramite(db).EstadoEntregaAsync([envios[0].EnvioId, 987654]);
        var vacio = await Tramite(db).EstadoEntregaAsync([]);

        Assert.Equal((ErrorType.NotFound, "La entrega no existe o no está a tu cargo."), (deLuis.ErrorType, deLuis.Error));
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
        Assert.Equal((ErrorType.Validation, "Indica al menos un envío."), (vacio.ErrorType, vacio.Error));
    }

    [Fact]
    public async Task Estado_DuenoYQuienEntregoEnNombre_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await EnNombreAsync(db, e);
        var envioId = (await db.TrasladosTramite.AsNoTracking().SingleAsync()).EnvioId;

        var dueno = await Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis).EstadoEntregaAsync([envioId]);
        var entrego = await Tramite(db).EstadoEntregaAsync([envioId]);

        Assert.Equal(EstadoEntregaQrEnum.Esperando, dueno.Value!.Estado);
        Assert.Equal(EstadoEntregaQrEnum.Esperando, entrego.Value!.Estado);
    }

    [Fact]
    public async Task Estado_Superadmin_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await SuperTramite(db, reloj).EstadoEntregaAsync([envios[0].EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEntregaQrEnum.Escaneado, r.Value!.Estado);
        Assert.Equal(Pedro, r.Value.EscaneadoPor);
    }

    // ------------------------------------------------------------------ Pendientes de Trámite

    [Fact]
    public async Task Pendientes_LoteTomado_SinCodigoConEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 2);
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Tramite(db, reloj: reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var propio = Assert.Single(r.Value!.PorConfirmar);
        // El token se conserva (es la clave del lote y la ruta de renovar); el código no.
        Assert.Equal(lote.Token, propio.Token);
        Assert.Null(propio.Codigo);
        Assert.True(propio.TieneCodigo);
        Assert.Equal(Pedro, propio.EscaneadoPor);
        Assert.Equal(Inicio.AddMinutes(1), propio.FechaEscaneo);
    }

    [Fact]
    public async Task Pendientes_TomadoYVencido_SinEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var r = await Tramite(db, reloj: reloj).ObtenerPendientesAsync();

        var propio = Assert.Single(r.Value!.PorConfirmar);
        Assert.True(propio.Vencido);
        Assert.Null(propio.EscaneadoPor);
        Assert.Equal(lote.Codigo, propio.Codigo);
    }

    // ------------------------------------------------------------------ Renovar con liberar

    [Fact]
    public async Task Renovar_Tomado_SinLiberar_Conflict()
    {
        // "Mostrar código" justo cuando Tecnología escanea: no suelta la toma ni da el código.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (envios, lote) = await LoteAsync(db, e, TimeProvider.System, 1);
        Assert.True((await PedroTec(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Tramite(db).RenovarEntregaAsync(lote.Token, liberar: false);
        var porEnvio = await Tramite(db).RenovarEntregaPorEnvioAsync(envios[0].EnvioId);

        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (r.ErrorType, r.Error));
        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (porEnvio.ErrorType, porEnvio.Error));
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.AsNoTracking().SingleAsync();
        Assert.Equal(lote.Token, traslado.TokenEntrega);
        Assert.Equal(UsuarioSoporte, traslado.EscaneoEntregaPorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
    }

    [Fact]
    public async Task Renovar_Tomado_Liberar_CodigoNuevoYTomaBorrada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(10));

        var r = await Tramite(db, reloj: reloj).RenovarEntregaAsync(lote.Token, liberar: true);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Token, r.Value!.Token);
        Assert.NotEqual(lote.Codigo, r.Value.Codigo);
        db.ChangeTracker.Clear();
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x =>
        {
            Assert.Equal(r.Value.Token, x.TokenEntrega);
            Assert.Null(x.EscaneoEntregaPorUsuarioId);
            Assert.Null(x.NombreEscaneoEntrega);
            Assert.Null(x.FechaEscaneoEntrega);
        });
        var liberados = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), liberados.Select(x => x.EnvioId).Order());
        Assert.All(liberados, x =>
        {
            Assert.Equal($"{Ana} generó otro código; {Pedro} ya no puede confirmar.", x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioTramite, x.UsuarioId);
            Assert.Equal(reloj.Ahora, x.Fecha);
        });
        // Quien entregó lo renovó: no es un código visto por un superadministrador.
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado));
        // El QR viejo ya no le sirve a Pedro; con el nuevo, otro de Tecnología lo toma.
        Assert.Equal(ErrorType.NotFound, (await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).ErrorType);
        var marta = await MartaTec(db, reloj).ObtenerLotePorTokenAsync(r.Value.Token, Celular);
        Assert.True(marta.IsSuccess, marta.Error);
        Assert.Equal(Marta, marta.Value!.EscaneadoPor);
    }

    [Fact]
    public async Task Renovar_SuperadminLibera_RegistraTambienCodigoRegenerado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await SuperTramite(db, reloj).RenovarEntregaAsync(lote.Token, liberar: true);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Codigo, r.Value!.Codigo);
        db.ChangeTracker.Clear();
        Assert.Null((await db.TrasladosTramite.AsNoTracking().SingleAsync()).EscaneoEntregaPorUsuarioId);
        var liberado = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado);
        Assert.Equal($"{NombreSuper} generó otro código; {Pedro} ya no puede confirmar.", liberado.Observaciones);
        Assert.Equal(SuperAdmin, liberado.UsuarioId);
        var regenerado = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado);
        Assert.Equal(envios[0].EnvioId, regenerado.EnvioId);
        Assert.Equal(SuperAdmin, regenerado.UsuarioId);
        // Lo vio: no puede tomarlo como Tecnología.
        var propio = await SuperTecnologia(db, reloj).ObtenerLotePorTokenAsync(r.Value.Token, Celular);
        Assert.Equal(ErrorType.Forbidden, propio.ErrorType);
    }

    [Fact]
    public async Task Renovar_SinTomaVigente_MismoCodigo()
    {
        // Sin toma, liberar no cambia nada: el mismo código si sigue vigente.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var (_, lote) = await LoteAsync(db, e, TimeProvider.System, 1);

        var sinLiberar = await Tramite(db).RenovarEntregaAsync(lote.Token, liberar: false);
        var conLiberar = await Tramite(db).RenovarEntregaAsync(lote.Token, liberar: true);

        Assert.Equal((lote.Token, lote.Codigo), (sinLiberar.Value!.Token, sinLiberar.Value.Codigo));
        Assert.Equal((lote.Token, lote.Codigo), (conLiberar.Value!.Token, conLiberar.Value.Codigo));
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
    }

    // ------------------------------------------------------------------ Liberar por envío

    [Fact]
    public async Task RenovarPorEnvio_SuperadminLoteAjenoTomado_LiberaConCodigoNuevo()
    {
        // La lista del superadministrador trae los lotes ajenos sin token: libera por envío.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var sinLiberar = await SuperTramite(db, reloj).RenovarEntregaPorEnvioAsync(envios[1].EnvioId);
        var r = await SuperTramite(db, reloj).RenovarEntregaPorEnvioAsync(envios[1].EnvioId, liberar: true);

        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {Pedro}."), (sinLiberar.ErrorType, sinLiberar.Error));
        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Token, r.Value!.Token);
        Assert.NotEqual(lote.Codigo, r.Value.Codigo);
        Assert.Equal(2, r.Value.Entregados);
        db.ChangeTracker.Clear();
        Assert.All(await db.TrasladosTramite.AsNoTracking().ToListAsync(), x =>
        {
            Assert.Equal(r.Value.Token, x.TokenEntrega);
            Assert.Null(x.EscaneoEntregaPorUsuarioId);
        });
        var liberados = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), liberados.Select(x => x.EnvioId).Order());
        Assert.All(liberados, x =>
        {
            Assert.Equal($"{NombreSuper} generó otro código; {Pedro} ya no puede confirmar.", x.Observaciones);
            Assert.Equal(SuperAdmin, x.UsuarioId);
        });
        var regenerados = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), regenerados.Select(x => x.EnvioId).Order());
        Assert.All(regenerados, x => Assert.Equal(SuperAdmin, x.UsuarioId));
    }

    [Fact]
    public async Task RenovarPorEnvio_QuienEntregoLibera_SinCodigoRegenerado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Tramite(db, reloj: reloj).RenovarEntregaPorEnvioAsync(envios[0].EnvioId, liberar: true);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Codigo, r.Value!.Codigo);
        db.ChangeTracker.Clear();
        Assert.Null((await db.TrasladosTramite.AsNoTracking().SingleAsync()).EscaneoEntregaPorUsuarioId);
        var liberado = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado);
        Assert.Equal($"{Ana} generó otro código; {Pedro} ya no puede confirmar.", liberado.Observaciones);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.CodigoRegenerado));
    }

    // ------------------------------------------------------------------ Código reemplazado

    [Fact]
    public async Task Estado_ConTokenViejo_CodigoReemplazado()
    {
        // El panel de Ana pregunta con su token; si otro generó un código nuevo, el suyo ya no sirve.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 2);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        var nuevo = await SuperTramite(db, reloj).RenovarEntregaAsync(lote.Token, liberar: true);
        Assert.True(nuevo.IsSuccess, nuevo.Error);
        int[] ids = [.. envios.Select(x => x.EnvioId)];

        var viejo = await Tramite(db, reloj: reloj).EstadoEntregaAsync(ids, lote.Token);
        var vigente = await Tramite(db, reloj: reloj).EstadoEntregaAsync(ids, nuevo.Value!.Token);
        var sinToken = await Tramite(db, reloj: reloj).EstadoEntregaAsync(ids);

        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null, CodigoReemplazado: true), viejo.Value);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), vigente.Value);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), sinToken.Value);
    }

    [Fact]
    public async Task Estado_ConTokenViejo_Confirmado_NoReemplazado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (envios, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        Assert.True((await PedroTec(db, reloj).RecibirAsync(
            await RecepcionTramiteConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: lote.Token), Celular)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Tramite(db, reloj: reloj).EstadoEntregaAsync([envios[0].EnvioId], lote.Token);

        Assert.Equal(EstadoEntregaQrEnum.Confirmado, r.Value!.Estado);
        Assert.False(r.Value.CodigoReemplazado);
    }

    [Fact]
    public async Task Renovar_TomadoYVencido_SinLiberar_GeneraNuevo()
    {
        // La toma terminó con el código: se renueva como cualquier lote vencido, y la toma vieja se borra.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var (_, lote) = await LoteAsync(db, e, reloj, 1);
        Assert.True((await PedroTec(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromHours(25));

        var r = await Tramite(db, reloj: reloj).RenovarEntregaAsync(lote.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Token, r.Value!.Token);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.AsNoTracking().SingleAsync();
        Assert.Null(traslado.EscaneoEntregaPorUsuarioId);
        Assert.Null(traslado.NombreEscaneoEntrega);
        Assert.Null(traslado.FechaEscaneoEntrega);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
        var marta = await MartaTec(db, reloj).ObtenerLotePorTokenAsync(r.Value.Token, Celular);
        Assert.Equal(Marta, marta.Value!.EscaneadoPor);
    }
}
