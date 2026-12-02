using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionFilialDePrueba;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La filial confirma lo que el chofer dice haberle dejado, como Transportación en la sede: con el
/// QR del teléfono del chofer, con su código corto o, sin ellos, indicando el motivo. Cada equipo
/// llega Recibido salvo que se marque Incompleto, Dañado o Falta, y eso queda como incidencia del
/// tramo del chofer.
/// </summary>
public sealed class RecepcionFilialServiceTests
{
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4539m, -70.7369m);
    private const int OtraFilialExternaId = 52;

    // ---------- bandeja ----------

    [Fact]
    public async Task Pendientes_LaFilialVeSoloLoSuyo_YSinElCodigoDelChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var mio = await EnCaminoAsync(e);
        var ajeno = await EnCaminoAsync(e, await OtraFilialAsync(e));
        var enRuta = await EnCaminoAsync(e);
        await EntregarAsync(db, mio);
        await EntregarAsync(db, ajeno);

        var r = await Servicio(db, Filial()).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var lote = Assert.Single(r.Value!.PorConfirmar);
        Assert.Equal(mio.EnvioId, Assert.Single(lote.Envios).EnvioId);
        // La bandeja no da el código: lo muestra el chofer.
        Assert.Null(lote.Token);
        Assert.Null(lote.Codigo);
        Assert.True(lote.TieneCodigo);
        Assert.Equal("Ramón Castillo", lote.Chofer);
        Assert.Equal(enRuta.EnvioId, Assert.Single(r.Value.EnTransito).EnvioId);
    }

    [Fact]
    public async Task Pendientes_OtroPerfil_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db, Transportacion()).ObtenerPendientesAsync();

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    // ---------- abrir el lote: QR de un solo uso ----------

    [Fact]
    public async Task LotePorCodigo_LoTomaYQuedaRegistrado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);

        var r = await Servicio(db, Filial()).ObtenerLotePorCodigoAsync(" " + entrega.Codigo.ToLowerInvariant() + " ", Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(entrega.Token, r.Value!.Token);
        Assert.Equal("Filial La Vega", r.Value.Filial);
        Assert.NotNull(r.Value.EscaneadoPor);
        db.ChangeTracker.Clear();
        Assert.Equal(EscenarioCustodia.UsuarioFilial, (await db.AsignacionesChofer.SingleAsync()).EscaneoSedePorUsuarioId);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoFilial).ToListAsync());
    }

    [Fact]
    public async Task LotePorToken_OtraPersonaDeLaFilial_YaLoEstaRecibiendo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);
        Assert.True((await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);

        var otra = await Servicio(db, Filial(Guid.NewGuid())).ObtenerLotePorTokenAsync(entrega.Token, Telefono);
        var otraVezLaMisma = await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono);

        Assert.Equal(ErrorType.Conflict, otra.ErrorType);
        Assert.StartsWith("Ya lo está recibiendo", otra.Error);
        Assert.True(otraVezLaMisma.IsSuccess, otraVezLaMisma.Error);
    }

    [Fact]
    public async Task LotePorToken_DesdeOtraFilial_ForbiddenYQuedaRegistrado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await OtraFilialAsync(e);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);

        var r = await Servicio(db, Filial(Guid.NewGuid(), OtraFilialExternaId)).ObtenerLotePorTokenAsync(entrega.Token, Telefono);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Null((await db.AsignacionesChofer.SingleAsync()).EscaneoSedePorUsuarioId);
        var intento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado);
        Assert.Contains("desde otra filial", intento.Observaciones);
    }

    [Fact]
    public async Task IntentoSinPermiso_ForbiddenYQuedaRegistrado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);

        var r = await Servicio(db, Transportacion()).RegistrarIntentoNoAutorizadoAsync(null, entrega.Codigo, Telefono);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        var intento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado);
        Assert.Contains("sin ser de la filial de destino", intento.Observaciones);
    }

    [Fact]
    public async Task ElChoferNoConfirmaSuPropiaEntrega()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);
        var chofer = FakeUserContext.Global(EscenarioCustodia.UsuarioChofer);

        var abrir = await Servicio(db, chofer).ObtenerLotePorTokenAsync(entrega.Token, Telefono);
        var recibir = await Servicio(db, chofer).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Qr, [envio.EnvioId], entrega.Token), Telefono);

        Assert.Equal(ErrorType.Forbidden, abrir.ErrorType);
        Assert.Equal(ErrorType.Forbidden, recibir.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task LoteVencido_SeMuestraSinTomarlo_YNoSeConfirmaConEl()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio, reloj);
        reloj.Avanzar(TimeSpan.FromDays(2));

        var abrir = await Servicio(db, Filial(), reloj).ObtenerLotePorTokenAsync(entrega.Token, Telefono);
        var recibir = await Servicio(db, Filial(), reloj).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Qr, [envio.EnvioId], entrega.Token), Telefono);
        var sinCodigo = await Servicio(db, Filial(), reloj).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.SinQr, [envio.EnvioId], motivo: Motivo), Telefono);

        Assert.True(abrir.IsSuccess, abrir.Error);
        Assert.True(abrir.Value!.Vencido);
        Assert.Null(abrir.Value.EscaneadoPor);
        Assert.Equal(ErrorType.Conflict, recibir.ErrorType);
        Assert.StartsWith("El código venció", recibir.Error);
        // Vencido, la filial igual lo recibe indicando el motivo.
        Assert.True(sinCodigo.IsSuccess, sinCodigo.Error);
    }

    // ---------- confirmar ----------

    [Fact]
    public async Task RecibirConQr_CierraElTramoDelChofer_YElCodigoYaNoSirve()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 2);
        var entrega = await EntregarAsync(db, envio);
        Assert.True((await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);

        var r = await Servicio(db, Filial()).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Qr, [envio.EnvioId], entrega.Token), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.NumeroEnvio], r.Value!.Recibidos);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoEnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.False(asignacion.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, asignacion.Resultado);
        Assert.Null(asignacion.TokenEntregaSede);
        Assert.Null(asignacion.CodigoEntregaSede);
        Assert.Null(asignacion.EscaneoSedePorUsuarioId);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionFilial);
        Assert.Equal(asignacion.AsignacionChoferId, evento.AsignacionChoferId);
        Assert.EndsWith("(con QR).", evento.Observaciones);
        Assert.All(await db.EnvioEquipos.Include(x => x.Equipo).Where(x => x.EnvioId == envio.EnvioId).ToListAsync(),
            x => Assert.Equal(e.Filial.UbicacionId, x.Equipo.UbicacionActualId));
        Assert.Equal(ErrorType.NotFound,
            (await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).ErrorType);
    }

    [Fact]
    public async Task RecibirConProblemas_IncidenciaDelChofer_YAvisoConElResumen()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, equipos: 3);
        var entrega = await EntregarAsync(db, envio);
        var equipos = await EquiposAsync(db, envio.EnvioId);

        var r = await Servicio(db, Filial()).RecibirAsync(Pedido(ViaRecepcionFilialEnum.Codigo, entrega.Token, null, new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos =
            [
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Incompleto, Comentario = " Sin cargador. " },
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía en la caja." },
                new EquipoRecogidoRequest { EnvioEquipoId = equipos[2], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
            ]
        }), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoEnFilialConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencias = await db.Incidencias.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.Equal(TiposIncidencia.Incompleto, incidencias[0].Tipo);
        Assert.Equal("Incompleto al recibir en Filial La Vega del chofer Ramón Castillo: Sin cargador.", incidencias[0].Descripcion);
        Assert.Equal(TiposIncidencia.Faltante, incidencias[1].Tipo);
        var aviso = await db.Notificaciones.FirstAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnRecepcionFilial);
        Assert.Equal($"Filial La Vega recibió el envío {envio.NumeroEnvio} del chofer Ramón Castillo. " +
            "Equipos con problema: 1 faltante y 1 incompleto.", aviso.Mensaje);
        Assert.EndsWith("(con código).", (await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionFilial)).Observaciones);
    }

    [Fact]
    public async Task RecibirSinQr_ExigeMotivo_YLoGuardaEnLaObservacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, envio);

        var sinMotivo = await Servicio(db, Filial()).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.SinQr, [envio.EnvioId], motivo: "  "), Telefono);
        var r = await RecibirSinQrAsync(db, envio.EnvioId, usuario: Filial());

        Assert.Equal(ErrorType.Validation, sinMotivo.ErrorType);
        Assert.True(r.IsSuccess, r.Error);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionFilial);
        Assert.EndsWith($"(sin el código del chofer: {Motivo}).", evento.Observaciones);
    }

    [Fact]
    public async Task RecibirConCodigo_LoQueElChoferNoMarco_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var marcado = await EnCaminoAsync(e);
        var sinMarcar = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, marcado);

        var r = await Servicio(db, Filial()).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Codigo, [marcado.EnvioId, sinMarcar.EnvioId], entrega.Token), Telefono);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("el chofer todavía no marcó la entrega", r.Error);
        // Todo o nada: el que sí venía en el código tampoco quedó recibido.
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionFilial, (await e.RecargarAsync(marcado)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task RecibirLoDeOtraFilial_NoDiceNiElNumero()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ajeno = await EnCaminoAsync(e, await OtraFilialAsync(e));

        var r = await RecibirSinQrAsync(db, ajeno.EnvioId, usuario: Filial());

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío #{ajeno.EnvioId} no puede recibirse: no viene hacia tu filial.", r.Error);
    }

    [Fact]
    public async Task NoLlego_DejarPendiente_ElRestoSigueConElMismoCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EnCaminoAsync(e);
        var otro = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, uno, otro);
        Assert.True((await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);

        var r = await Servicio(db, Filial()).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Qr, [uno.EnvioId], entrega.Token), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.PendienteRecepcionFilial, (await e.RecargarAsync(otro)).EstadoEnvio.Codigo);
        var pendiente = await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == otro.EnvioId);
        Assert.Equal(entrega.Token, pendiente.TokenEntregaSede);
        // Quien lo tomó ya terminó: lo que queda vuelve a Esperando y otra persona puede tomarlo.
        Assert.Null(pendiente.EscaneoSedePorUsuarioId);
        Assert.True((await Servicio(db, Filial(Guid.NewGuid())).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);
    }

    // ---------- liberar ----------

    [Fact]
    public async Task Liberar_SueltaLaToma_YQuedaRegistrado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);
        var admin = FakeUserContext.Global(Guid.NewGuid());
        var sinTomar = await Servicio(db, admin).LiberarPorEnvioAsync(envio.EnvioId);
        Assert.True((await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);

        var r = await Servicio(db, admin).LiberarPorEnvioAsync(envio.EnvioId);

        Assert.Equal(ErrorType.Conflict, sinTomar.ErrorType);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Null(asignacion.EscaneoSedePorUsuarioId);
        Assert.Equal(entrega.Token, asignacion.TokenEntregaSede);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado).ToListAsync());
    }

    // ---------- el lado del chofer ----------

    [Fact]
    public async Task EntregarEnFilial_EnviosDeDosFiliales_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var mio = await EnCaminoAsync(e);
        var ajeno = await EnCaminoAsync(e, await OtraFilialAsync(e));

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [mio.EnvioId, ajeno.EnvioId] }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Contains("entrega en cada filial solo lo suyo", r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(mio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task EntregarEnFilial_UnLote_UnSoloCodigoParaTodos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EnCaminoAsync(e);
        var otro = await EnCaminoAsync(e);

        var entrega = await EntregarAsync(db, uno, otro);

        Assert.Equal(2, entrega.Entregados);
        var filas = await db.AsignacionesChofer.AsNoTracking().ToListAsync();
        Assert.All(filas, x => Assert.Equal(entrega.Token, x.TokenEntregaSede));
        Assert.All(filas, x => Assert.Equal(entrega.Codigo, x.CodigoEntregaSede));
    }

    /// <summary>Lo que el chofer marcó antes de esta versión no tiene código: "Mostrar código" se lo genera, sin volver a avisar.</summary>
    [Fact]
    public async Task EntregarEnFilial_YaMarcadoSinCodigo_SoloLeDaElCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await EntregarAsync(db, envio);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        asignacion.TokenEntregaSede = null;
        asignacion.CodigoEntregaSede = null;
        asignacion.FechaCodigoEntregaSede = null;
        asignacion.VenceCodigoEntregaSede = null;
        await db.SaveChangesAsync();
        var avisos = await db.Notificaciones.CountAsync();
        var historial = await db.HistorialEstadosEnvio.CountAsync();

        var r = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);
        var otraVez = await Chofer(db).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [envio.EnvioId] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(r.Value!.Token, (await db.AsignacionesChofer.AsNoTracking().SingleAsync()).TokenEntregaSede);
        Assert.Equal(avisos, await db.Notificaciones.CountAsync());
        Assert.Equal(historial, await db.HistorialEstadosEnvio.CountAsync());
        Assert.Equal(ErrorType.Conflict, otraVez.ErrorType);
    }

    [Fact]
    public async Task EstadoDelQr_Escaneado_YConfirmadoConQuien()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio);
        var esperando = await Chofer(db).EstadoEntregaSedeAsync([envio.EnvioId], entrega.Token);
        Assert.True((await Servicio(db, Filial()).ObtenerLotePorTokenAsync(entrega.Token, Telefono)).IsSuccess);
        var escaneado = await Chofer(db).EstadoEntregaSedeAsync([envio.EnvioId], entrega.Token);
        Assert.True((await Servicio(db, Filial()).RecibirAsync(
            await TodoAsync(db, ViaRecepcionFilialEnum.Qr, [envio.EnvioId], entrega.Token), Telefono)).IsSuccess);

        var confirmado = await Chofer(db).EstadoEntregaSedeAsync([envio.EnvioId], entrega.Token);

        Assert.Equal(EstadoEntregaQrEnum.Esperando, esperando.Value!.Estado);
        Assert.Equal(EstadoEntregaQrEnum.Escaneado, escaneado.Value!.Estado);
        Assert.True(confirmado.IsSuccess, confirmado.Error);
        Assert.Equal(EstadoEntregaQrEnum.Confirmado, confirmado.Value!.Estado);
        Assert.Equal("Usuario de la filial", confirmado.Value.ConfirmadoPor);
    }

    [Fact]
    public async Task Renovar_ElCodigoVencido_DaUnoNuevoAlLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await EnCaminoAsync(e);
        var entrega = await EntregarAsync(db, envio, reloj);
        reloj.Avanzar(TimeSpan.FromDays(2));

        var r = await Chofer(db, reloj).RenovarEntregaSedeAsync(entrega.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(entrega.Token, r.Value!.Token);
        db.ChangeTracker.Clear();
        Assert.Equal(r.Value.Token, (await db.AsignacionesChofer.SingleAsync()).TokenEntregaSede);
        Assert.True((await Servicio(db, Filial(), reloj).ObtenerLotePorTokenAsync(r.Value.Token, Telefono)).IsSuccess);
    }

    // ---------- apoyo ----------

    private static async Task<Envio> EnCaminoAsync(EscenarioCustodia e, Ubicacion? destino = null, int equipos = 1)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial, equipos: equipos, chofer: e.Chofer);
        if (destino is not null) envio.UbicacionDestinoId = destino.UbicacionId;
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static async Task<Ubicacion> OtraFilialAsync(EscenarioCustodia e)
    {
        var existente = await e.Db.Ubicaciones.FirstOrDefaultAsync(x => x.FilialExternaId == OtraFilialExternaId);
        if (existente is not null) return existente;
        var moca = new Ubicacion { Nombre = "Filial Moca", CodigoCentro = "MOCA", FilialExternaId = OtraFilialExternaId, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        e.Db.Ubicaciones.Add(moca);
        await e.Db.SaveChangesAsync();
        return moca;
    }

    private static async Task<EntregaSedeResponse> EntregarAsync(SistemaEnviosDbContext db, params Envio[] envios) =>
        await EntregarAsync(db, envios, null);

    private static Task<EntregaSedeResponse> EntregarAsync(SistemaEnviosDbContext db, Envio envio, TimeProvider reloj) =>
        EntregarAsync(db, [envio], reloj);

    private static async Task<EntregaSedeResponse> EntregarAsync(SistemaEnviosDbContext db, Envio[] envios, TimeProvider? reloj)
    {
        var r = await Chofer(db, reloj).EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Flota);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        return r.Value!;
    }

    private static IUserContext Filial(Guid? usuario = null, int filial = EscenarioCustodia.FilialExternaId) =>
        FakeUserContext.ConRoles(usuario ?? EscenarioCustodia.UsuarioFilial, "Administrador de Filial", filial, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(Guid.NewGuid(), "Encargado Transportación", 30, "Encargado Transportación");

    private static ChoferService Chofer(SistemaEnviosDbContext db, TimeProvider? reloj = null) =>
        new(db, new UnitOfWork(db), new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
