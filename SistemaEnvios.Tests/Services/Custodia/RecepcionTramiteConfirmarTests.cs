using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Soporte técnico confirma con su propia sesión lo que Trámite y Archivo entregó, verificando
/// equipo por equipo en el mismo paso: leyendo el QR de Trámite o escribiendo su código. Desde la
/// PC con motivo, solo lo que quedó sin traslado (huérfano). Recién ahí el envío queda recibido por
/// Tecnología y el traslado se cierra.
/// </summary>
public sealed class RecepcionTramiteConfirmarTests
{
    private const string Pedro = "Pedro Soporte";
    private static readonly DatosDispositivo Celular = new("10.1.2.9", "iPhone", 18.4861m, -69.9312m);
    private static readonly DatosDispositivo Pc = new("10.0.0.8", "Firefox", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Recibir_Qr_TodoRecibido_QuedaRecibidoTecnologiaYCierraTraslado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(2), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Tramite(db), envios);
        var lote = await EntregarAsync(db, Tramite(db), envios);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, envios, token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value!.Recibidos);
        db.ChangeTracker.Clear();
        foreach (var envio in envios)
        {
            var ahora = await e.RecargarAsync(envio);
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, ahora.EstadoEnvio.Codigo);
            Assert.NotNull(ahora.FechaFinalizacion);
        }
        Assert.All(await db.TrasladosTramite.ToListAsync(), x => Assert.False(x.Activo));
        var recepciones = await db.Recepciones.Include(x => x.Equipos).ToListAsync();
        Assert.Equal(2, recepciones.Count);
        Assert.All(recepciones, x =>
        {
            Assert.Equal(EstadoRecepcionEnum.Completada, x.EstadoRecepcion);
            Assert.Equal(UsuarioSoporte, x.UsuarioQueAsignoId);
            Assert.Equal(UsuarioSoporte, x.UsuarioQueRecibioId);
            Assert.All(x.Equipos, q => Assert.Equal(EstadoRecepcionEquipoEnum.Verificado, q.EstadoRecepcionEquipo));
        });
        Assert.Equal(3, recepciones.Sum(x => x.Equipos.Count));
        Assert.All(await db.Equipos.ToListAsync(), x => Assert.Equal(e.Tecnologia.UbicacionId, x.UbicacionActualId));
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    [Fact]
    public async Task Recibir_Codigo_Ok()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        // Escrito a mano: en minúsculas y con espacios.
        var r = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: $" {lote.Codigo[..3].ToLowerInvariant()} {lote.Codigo[3..]} "), Celular);
        var inexistente = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: "ZZZZZZ"), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        // Ya confirmado: ese envío lo recibió Pedro.
        Assert.Equal(ErrorType.Conflict, inexistente.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} ya lo confirmó {Pedro}.", inexistente.Error);
    }

    [Fact]
    public async Task Recibir_Codigo_Inexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: "ZZZZZZ"), Celular);
        var qr = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: Guid.NewGuid()), Celular);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("No hay ninguna entrega por confirmar con ese código.", r.Error);
        Assert.Equal(ErrorType.NotFound, qr.ErrorType);
    }

    [Fact]
    public async Task Recibir_Qr_TokenVencido_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);
        reloj.Avanzar(TimeSpan.FromHours(2));
        const string Mensaje = "El código venció: pídele a Trámite y Archivo que genere uno nuevo.";

        var qr = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: lote.Token), Celular);
        var codigo = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: lote.Codigo), Celular);
        // Desde la PC, con motivo, tampoco: lo tiene Trámite, que genera uno nuevo.
        var sinQr = await Servicio(db, reloj).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Se le apagó el teléfono."), Pc);

        Assert.Equal(ErrorType.Conflict, qr.ErrorType);
        Assert.Equal(Mensaje, qr.Error);
        Assert.Equal(ErrorType.Conflict, codigo.ErrorType);
        Assert.Equal(Mensaje, codigo.Error);
        Assert.Equal(ErrorType.Validation, sinQr.ErrorType);
        Assert.Equal(RecepcionTramiteService.LoTieneTramite(envio.NumeroEnvio), sinQr.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);

        // Trámite genera uno nuevo y con ese sí.
        var nuevo = await Tramite(db, reloj: reloj).RenovarEntregaAsync(lote.Token, liberar: false);
        Assert.True(nuevo.IsSuccess, nuevo.Error);
        db.ChangeTracker.Clear();
        var conNuevo = await Servicio(db, reloj).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: nuevo.Value!.Token), Celular);
        Assert.True(conNuevo.IsSuccess, conNuevo.Error);
    }

    [Fact]
    public async Task Recibir_Codigo_ParametroBajadoDespues_ValeLoQueSeGuardo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);
        // El superadministrador lo baja a 30 min: el código ya generado sigue valiendo sus 2 h.
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia)).Valor = 30;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(90));

        var r = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: lote.Codigo), Celular);

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Recibir_Codigo_FilaSinVencimientoGuardado_UsaElParametroVigente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);
        // Un traslado de antes de la columna: cuenta desde FechaCodigoEntrega con el valor de hoy.
        (await db.TrasladosTramite.SingleAsync()).VenceCodigoEntrega = null;
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia)).Valor = 60;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(60));

        var r = await Servicio(db, reloj).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: lote.Codigo), Celular);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Recibir_Qr_EnvioDeOtroLote_Validation()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var delLote = await e.EnvioEnTransportacionAsync(1);
        var deOtro = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), delLote, deOtro);
        var lote = await EntregarAsync(db, Tramite(db), delLote);
        await EntregarAsync(db, Tramite(db), deOtro);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [delLote, deOtro], token: lote.Token), Celular);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal($"El envío {deOtro.NumeroEnvio} no es de esta entrega.", r.Error);
        Assert.Empty(await db.Recepciones.ToListAsync());
    }

    [Fact]
    public async Task Recibir_Qr_SoloParteDelLote_ElRestoSiguePorConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var llego = await e.EnvioEnTransportacionAsync(1);
        var noLlego = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), llego, noLlego);
        var lote = await EntregarAsync(db, Tramite(db), llego, noLlego);

        // "No llegó, dejar pendiente": la pantalla manda solo lo que llegó.
        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [llego], token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(noLlego)).EstadoEnvio.Codigo);
        var pendiente = await db.TrasladosTramite.SingleAsync(x => x.EnvioId == noLlego.EnvioId);
        Assert.True(pendiente.Activo);
        Assert.Equal(lote.Token, pendiente.TokenEntrega);
    }

    /// <summary>
    /// Sin código no se recibe nada que tenga traslado de Trámite activo: ni lo entregado con el
    /// código vigente, ni lo entregado antes de que existiera el QR (sin token), ni lo que Trámite
    /// trajo sin marcar la entrega. (El código vencido, en <see cref="Recibir_Qr_TokenVencido_Conflict"/>.)
    /// Nada cambia: ni el envío, ni el traslado, ni se abre recepción.
    /// </summary>
    [Theory]
    [InlineData("vigente")]
    [InlineData("sinToken")]
    [InlineData("sinDeclarar")]
    public async Task Recibir_SinQr_ConTrasladoActivo_Validation(string caso)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        if (caso != "sinDeclarar") await EntregarAsync(db, Tramite(db), envio);
        if (caso == "sinToken")
        {
            // Entregado antes del despliegue del QR: sin token ni código.
            var traslado = await db.TrasladosTramite.SingleAsync();
            (traslado.TokenEntrega, traslado.CodigoEntrega, traslado.FechaCodigoEntrega, traslado.VenceCodigoEntrega) = (null, null, null, null);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        var estado = (await e.RecargarAsync(envio)).EstadoEnvio.Codigo;
        db.ChangeTracker.Clear();

        var r = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Prueba"), Pc);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(
            $"El envío {envio.NumeroEnvio} lo tiene Trámite y Archivo: recíbelo con su QR o su código. Si venció, pídele que lo genere de nuevo.",
            r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(estado, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var despues = await db.TrasladosTramite.SingleAsync();
        Assert.True(despues.Activo);
        Assert.Null(despues.EntregadoPorUsuarioId);
        Assert.Equal(caso == "sinDeclarar", despues.FechaEntrega is null);
        Assert.Empty(await db.Recepciones.ToListAsync());
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite).ToListAsync());
    }

    /// <summary>
    /// Todo o nada: con un huérfano (se podría recibir sin código) y uno que tiene Trámite, se
    /// rechaza el lote entero y el mensaje nombra el que tiene Trámite.
    /// </summary>
    [Fact]
    public async Task Recibir_SinQr_HuerfanoYUnoConTraslado_NoRecibeNinguno()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var huerfano = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);
        var conTraslado = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), conTraslado);
        await EntregarAsync(db, Tramite(db), conTraslado);

        var r = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [huerfano, conTraslado], motivo: "Desde la PC."), Pc);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(RecepcionTramiteService.LoTieneTramite(conTraslado.NumeroEnvio), r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(huerfano)).EstadoEnvio.Codigo);
        Assert.Empty(await db.Recepciones.ToListAsync());
    }

    /// <summary>Sin traslado activo (huérfano) sí: no hay código ni nadie de Trámite que lo genere.</summary>
    [Theory]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo)]
    public async Task Recibir_SinQr_Huerfano_ConMotivo_Ok(string estado)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(estado);

        var r = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "  Quedó sin traslado.  "), Pc);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ab  ")]
    public async Task Recibir_SinQr_SinMotivo_Validation(string? motivo)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: motivo), Pc);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Indica por qué recibes sin el código de Trámite (entre 3 y 500 caracteres).", r.Error);
    }

    /// <summary>
    /// Trámite dejó los equipos sin marcar "Entregué en Tecnología": no tiene código, así que no
    /// se recibe (ni con QR ni sin él) hasta que lo marque. No se anota una entrega en su nombre.
    /// </summary>
    [Fact]
    public async Task Recibir_DesdeRecibidoTramite_NiConQrNiSinQr()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);

        var qr = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: Guid.NewGuid()), Celular);
        var r = await Servicio(db).RecibirAsync(
            await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Lo dejó sin marcar."), Pc);

        Assert.Equal(ErrorType.NotFound, qr.ErrorType);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(RecepcionTramiteService.LoTieneTramite(envio.NumeroEnvio), r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Null(traslado.FechaEntrega);
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
    }

    [Fact]
    public async Task Recibir_ConDanadoYFalta_CreaIncidenciasTipificadasYAvisoATramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(3);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var lineas = await EquiposAsync(db, envio);

        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionTramiteEnum.Qr, token: lote.Token, envios: new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos =
            [
                new EquipoRecogidoRequest { EnvioEquipoId = lineas[0], Resultado = ResultadoRecogidaEquipoEnum.Recibido },
                new EquipoRecogidoRequest { EnvioEquipoId = lineas[1], Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = " Pantalla rota. " },
                new EquipoRecogidoRequest { EnvioEquipoId = lineas[2], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía en la caja." }
            ]
        }), Pc);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencias = await db.Incidencias.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.Equal((lineas[1], TiposIncidencia.Dano, $"Dañado al recibir en Tecnología de {Ana}: Pantalla rota."),
            (incidencias[0].EnvioEquipoId!.Value, incidencias[0].Tipo, incidencias[0].Descripcion));
        Assert.Equal((lineas[2], TiposIncidencia.Faltante, $"Falta al recibir en Tecnología de {Ana}: No venía en la caja."),
            (incidencias[1].EnvioEquipoId!.Value, incidencias[1].Tipo, incidencias[1].Descripcion));
        Assert.All(incidencias, x =>
        {
            Assert.Null(x.TransporteId);
            Assert.Equal(UsuarioSoporte, x.UsuarioCreacionId);
        });
        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia);
        Assert.Equal(AvisosDeCustodia.DestinoTramite, aviso.DestinatarioRol);
        Assert.Equal("Equipos con problema al recibir en Tecnología", aviso.Titulo);
        Assert.Equal($"Tecnología recibió el envío {envio.NumeroEnvio} de {Ana}. Equipos con problema: 1 faltante y 1 dañado.", aviso.Mensaje);
        var verificados = await db.RecepcionEquipos.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal([EstadoRecepcionEquipoEnum.Verificado, EstadoRecepcionEquipoEnum.VerificadoConIncidencia, EstadoRecepcionEquipoEnum.VerificadoConIncidencia],
            verificados.Select(x => x.EstadoRecepcionEquipo));
        Assert.Equal([null, "Pantalla rota.", "No venía en la caja."], verificados.Select(x => x.Observaciones));
        Assert.Equal(EstadoRecepcionEnum.CompletadaConIncidencia, (await db.Recepciones.SingleAsync()).EstadoRecepcion);
    }

    [Fact]
    public async Task Recibir_EnNombreDe_IncidenciaYAvisoDicenQuienEntrego()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);
        var entrega = await Tramite(db).EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Luis salió" }, Pc);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();
        var linea = (await EquiposAsync(db, envio))[0];

        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionTramiteEnum.Qr, token: entrega.Value!.Token, envios: new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = linea, Resultado = ResultadoRecogidaEquipoEnum.Incompleto, Comentario = "Sin cargador." }]
        }), Celular);

        Assert.True(r.IsSuccess, r.Error);
        // Quien estuvo frente a soporte fue Ana, no Luis.
        Assert.Equal($"Incompleto al recibir en Tecnología de {Ana}: Sin cargador.", (await db.Incidencias.SingleAsync()).Descripcion);
        Assert.Equal($"Tecnología recibió el envío {envio.NumeroEnvio} de {Ana}. Equipos con problema: 1 incompleto.",
            (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia)).Mensaje);
    }

    /// <summary>
    /// El equipo ya venía dañado de un tramo anterior y soporte lo confirma tal cual: no es culpa
    /// de Trámite. Entra con incidencia (la que ya tenía, como observación), sin otra ni aviso.
    /// </summary>
    [Fact]
    public async Task Recibir_ProblemaConocidoSinCambios_NoCreaIncidenciaNiAviso()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var lineas = await EquiposAsync(db, envio);
        const string original = "Dañado al recoger en Transportación: pantalla rota.";
        await IncidenciaAsync(db, envio, lineas[0], TiposIncidencia.Dano, original);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.Qr,
            Token = lote.Token,
            EquiposConProblemaConocido = [lineas[0]],
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos =
                    [
                        new EquipoRecogidoRequest { EnvioEquipoId = lineas[0], Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = original },
                        new EquipoRecogidoRequest { EnvioEquipoId = lineas[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                    ]
                }
            ]
        }, Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal(original, (await db.Incidencias.SingleAsync()).Descripcion);
        Assert.Empty(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).ToListAsync());
        var verificados = await db.RecepcionEquipos.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal([EstadoRecepcionEquipoEnum.VerificadoConIncidencia, EstadoRecepcionEquipoEnum.Verificado],
            verificados.Select(x => x.EstadoRecepcionEquipo));
        Assert.Equal(original, verificados[0].Observaciones);
        Assert.Equal(EstadoRecepcionEnum.CompletadaConIncidencia, (await db.Recepciones.SingleAsync()).EstadoRecepcion);
    }

    /// <summary>
    /// Con un problema conocido sin cambios y otro nuevo en el mismo envío, solo el nuevo crea
    /// incidencia y cuenta en el aviso a Trámite.
    /// </summary>
    [Fact]
    public async Task Recibir_ProblemaConocidoYUnoNuevo_SoloElNuevoCuenta()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var lineas = await EquiposAsync(db, envio);
        await IncidenciaAsync(db, envio, lineas[0], TiposIncidencia.Incompleto, "Incompleto: sin cargador.");
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.Qr,
            Token = lote.Token,
            EquiposConProblemaConocido = [lineas[0]],
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos =
                    [
                        new EquipoRecogidoRequest { EnvioEquipoId = lineas[0], Resultado = ResultadoRecogidaEquipoEnum.Incompleto, Comentario = "Incompleto: sin cargador." },
                        new EquipoRecogidoRequest { EnvioEquipoId = lineas[1], Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Carcasa partida." }
                    ]
                }
            ]
        }, Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var incidencias = await db.Incidencias.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(["Incompleto: sin cargador.", $"Dañado al recibir en Tecnología de {Ana}: Carcasa partida."],
            incidencias.Select(x => x.Descripcion));
        Assert.Equal($"Tecnología recibió el envío {envio.NumeroEnvio} de {Ana}. Equipos con problema: 1 dañado.",
            (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia)).Mensaje);
    }

    /// <summary>
    /// Soporte cambió el texto del problema conocido: la pantalla no manda la marca, y es un
    /// problema nuevo como cualquiera (incidencia nueva y aviso a Trámite).
    /// </summary>
    [Fact]
    public async Task Recibir_ProblemaConocidoConOtroComentario_CreaIncidenciaNueva()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var linea = (await EquiposAsync(db, envio))[0];
        await IncidenciaAsync(db, envio, linea, TiposIncidencia.Dano, "Dañado al recoger en Transportación: pantalla rota.");
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionTramiteEnum.Qr, token: lote.Token, envios: new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = linea, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Ahora además la bisagra rota." }]
        }), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(2, await db.Incidencias.CountAsync());
        Assert.Contains(await db.Incidencias.Select(x => x.Descripcion).ToListAsync(),
            x => x == $"Dañado al recibir en Tecnología de {Ana}: Ahora además la bisagra rota.");
        Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).ToListAsync());
    }

    /// <summary>
    /// La marca de "problema conocido" se comprueba en el servidor. Si el equipo no tiene ese
    /// problema (ninguno, u otro tipo), no se rechaza: cuenta como problema nuevo, así el reporte
    /// de soporte nunca se pierde.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(TiposIncidencia.Incompleto)]
    public async Task Recibir_DiceProblemaConocidoSinTenerlo_CuentaComoNuevo(string? tipoPrevio)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var linea = (await EquiposAsync(db, envio))[0];
        if (tipoPrevio is not null) await IncidenciaAsync(db, envio, linea, tipoPrevio, "Incompleto: sin cargador.");
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(new RecibirDeTramiteRequest
        {
            Via = ViaRecepcionTramiteEnum.Qr,
            Token = lote.Token,
            EquiposConProblemaConocido = [linea],
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = linea, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Incompleto: sin cargador." }]
                }
            ]
        }, Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(tipoPrevio is null ? 1 : 2, await db.Incidencias.CountAsync());
        Assert.Contains(await db.Incidencias.ToListAsync(),
            x => x.Tipo == TiposIncidencia.Dano && x.Descripcion == $"Dañado al recibir en Tecnología de {Ana}: Incompleto: sin cargador.");
        Assert.Single(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).ToListAsync());
    }

    [Fact]
    public async Task Recibir_EquipoEnFalta_NoSeMueveATecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var lineas = await EquiposAsync(db, envio);

        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionTramiteEnum.Qr, token: lote.Token, envios: new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos =
            [
                new EquipoRecogidoRequest { EnvioEquipoId = lineas[0], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía." },
                new EquipoRecogidoRequest { EnvioEquipoId = lineas[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
            ]
        }), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.Equipo.UbicacionActualId).ToListAsync();
        Assert.Equal([e.Filial.UbicacionId, e.Tecnologia.UbicacionId], equipos);
    }

    [Fact]
    public async Task Recibir_TodosYaFaltantes_QuedaConIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        foreach (var linea in await EquiposAsync(db, envio))
            await IncidenciaAsync(db, envio, linea, TiposIncidencia.Faltante, "Falta al recibir en Transportación del chofer Ramón: no venía.");
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(Pedido(ViaRecepcionTramiteEnum.Qr, token: lote.Token,
            envios: new RecogerEnvioRequest { EnvioId = envio.EnvioId, Equipos = [] }), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var verificados = await db.RecepcionEquipos.ToListAsync();
        Assert.Equal(2, verificados.Count);
        Assert.All(verificados, x =>
        {
            Assert.Equal(EstadoRecepcionEquipoEnum.VerificadoConIncidencia, x.EstadoRecepcionEquipo);
            Assert.Equal("No llegó: se reportó como faltante en el camino.", x.Observaciones);
        });
        // Ni incidencias nuevas ni aviso: el faltante ya estaba reportado.
        Assert.Equal(2, await db.Incidencias.CountAsync());
        Assert.Empty(await db.Notificaciones.Where(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia).ToListAsync());
        Assert.All(await db.Equipos.ToListAsync(), x => Assert.Equal(e.Filial.UbicacionId, x.UbicacionActualId));
    }

    [Fact]
    public async Task Recibir_RecepcionAbiertaPrevia_LaContinua()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var lineas = await EquiposAsync(db, envio);
        // A medio verificar antes del despliegue: un equipo ya verificado.
        var otroSoporte = Guid.NewGuid();
        db.Recepciones.Add(new Recepcion
        {
            EnvioId = envio.EnvioId, EstadoRecepcion = EstadoRecepcionEnum.EnProceso, UsuarioQueAsignoId = otroSoporte,
            Equipos = [new RecepcionEquipo { EnvioEquipoId = lineas[0], EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Verificado, FechaVerificacion = Inicio }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var conAmbos = await Servicio(db).RecibirAsync(await TodosAsync(db, ViaRecepcionTramiteEnum.Qr, envio, lineas, lote.Token), Celular);
        var r = await Servicio(db).RecibirAsync(await TodosAsync(db, ViaRecepcionTramiteEnum.Qr, envio, [lineas[1]], lote.Token), Celular);

        Assert.Equal(ErrorType.Validation, conAmbos.ErrorType);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var recepcion = await db.Recepciones.Include(x => x.Equipos).SingleAsync();
        Assert.Equal(EstadoRecepcionEnum.Completada, recepcion.EstadoRecepcion);
        Assert.Equal(otroSoporte, recepcion.UsuarioQueAsignoId);
        Assert.Equal(UsuarioSoporte, recepcion.UsuarioQueRecibioId);
        Assert.Equal(2, recepcion.Equipos.Count);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recibir_RecepcionAbiertaConPendiente_NoDuplicaElEquipo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var linea = (await EquiposAsync(db, envio))[0];
        db.Recepciones.Add(new Recepcion
        {
            EnvioId = envio.EnvioId, EstadoRecepcion = EstadoRecepcionEnum.Pendiente, UsuarioQueAsignoId = Guid.NewGuid(),
            Equipos = [new RecepcionEquipo { EnvioEquipoId = linea, EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Pendiente }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).RecibirAsync(await TodosAsync(db, ViaRecepcionTramiteEnum.Qr, envio, [linea], lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        var fila = await db.RecepcionEquipos.SingleAsync();
        Assert.Equal(EstadoRecepcionEquipoEnum.Verificado, fila.EstadoRecepcionEquipo);
        Assert.NotNull(fila.FechaVerificacion);
    }

    [Fact]
    public async Task Recibir_ConfirmaQuienEntrego_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);
        var entrega = await Tramite(db).EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Luis salió" }, Pc);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();
        // Ana entregó en nombre de Luis y además tiene un usuario Global.
        IUserContext ana = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, Ana, ["Programador Senior"]);

        var qr = await Servicio(db, usuario: ana).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: entrega.Value!.Token), Celular);
        var sinQr = await Servicio(db, usuario: ana).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Desde la PC."), Pc);

        Assert.Equal(ErrorType.Forbidden, qr.ErrorType);
        Assert.Equal("No puedes confirmar una entrega tuya.", qr.Error);
        // Sin código, ni ella ni nadie: lo tiene Trámite.
        Assert.Equal(ErrorType.Validation, sinQr.ErrorType);
        Assert.Equal(RecepcionTramiteService.LoTieneTramite(envio.NumeroEnvio), sinQr.Error);
        Assert.Empty(await db.Recepciones.ToListAsync());
    }

    [Fact]
    public async Task Recibir_ConfirmaElDuenoDelTraslado_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), envio);
        var entrega = await Tramite(db).EntregarEnNombreAsync(new EntregarEnNombreRequest { EnvioId = envio.EnvioId, Motivo = "Luis salió" }, Pc);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();
        IUserContext luis = new FakeUserContextConNombre(EscenarioCustodia.UsuarioOtroTramite, Luis, ["Programador Senior"]);

        var r = await Servicio(db, usuario: luis).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Codigo, [envio], codigo: entrega.Value!.Codigo), Celular);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("No puedes confirmar una entrega tuya.", r.Error);
    }

    [Fact]
    public async Task Recibir_ConfirmaPropia_PermitidaConOpcion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        IUserContext ana = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, Ana, ["Programador Senior"]);

        var r = await Servicio(db, usuario: ana, permitirEntregaPropia: true)
            .RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
    }

    [Fact]
    public async Task Recibir_PerfilTramite_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        IUserContext otro = new FakeUserContextConNombre(Guid.NewGuid(), "Marta Tramite", [RolTramite]);

        var r = await Servicio(db, usuario: otro).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: lote.Token), Celular);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("Solo Tecnología puede recibir lo que entrega Trámite y Archivo.", r.Error);
    }

    [Fact]
    public async Task Recibir_FaltaUnEquipoPorInformar_Validation()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var ajeno = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var lineas = await EquiposAsync(db, envio);
        var deOtro = (await EquiposAsync(db, ajeno))[0];

        var falta = await Servicio(db).RecibirAsync(await TodosAsync(db, ViaRecepcionTramiteEnum.Qr, envio, [lineas[0]], lote.Token), Celular);
        var ajenos = await Servicio(db).RecibirAsync(await TodosAsync(db, ViaRecepcionTramiteEnum.Qr, envio, [lineas[0], deOtro], lote.Token), Celular);

        Assert.Equal(ErrorType.Validation, falta.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio}: faltan equipos por verificar.", falta.Error);
        Assert.Equal(ErrorType.Validation, ajenos.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio}: los equipos indicados no son los del envío.", ajenos.Error);
    }

    [Fact]
    public async Task Recibir_LoteConUnoInvalido_NoGuardaNinguno()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bueno = await e.EnvioEnTransportacionAsync(1);
        var malo = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), bueno, malo);
        var lote = await EntregarAsync(db, Tramite(db), bueno, malo);
        var request = await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [bueno, malo], token: lote.Token);
        request.Envios[1] = new RecogerEnvioRequest { EnvioId = malo.EnvioId, Equipos = [request.Envios[1].Equipos[0]] };

        var r = await Servicio(db).RecibirAsync(request, Celular);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Contains(malo.NumeroEnvio, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(bueno)).EstadoEnvio.Codigo);
        Assert.Empty(await db.Recepciones.ToListAsync());
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite).ToListAsync());
        Assert.All(await db.TrasladosTramite.ToListAsync(), x => Assert.True(x.Activo));
    }

    [Fact]
    public async Task Recibir_LimpiaTokenYCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: lote.Token), Celular);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.Null(traslado.TokenEntrega);
        Assert.Null(traslado.CodigoEntrega);
        Assert.Null(traslado.FechaCodigoEntrega);
        Assert.Equal(ErrorType.NotFound, (await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).ErrorType);
    }

    [Theory]
    [InlineData(ViaRecepcionTramiteEnum.Qr, "Recibido en Tecnología por Pedro Soporte (con QR).")]
    [InlineData(ViaRecepcionTramiteEnum.Codigo, "Recibido en Tecnología por Pedro Soporte (con código).")]
    [InlineData(ViaRecepcionTramiteEnum.SinQr, "Recibido en Tecnología por Pedro Soporte (sin el código de Trámite: Se le apagó el teléfono.).")]
    public async Task Recibir_EventoYHistorial_ConObservacionDeLaVia(ViaRecepcionTramiteEnum via, string observacion)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // Sin código solo se recibe un huérfano (sin traslado activo); con QR o código, una entrega.
        Envio envio;
        EntregaTramiteResponse? lote = null;
        if (via == ViaRecepcionTramiteEnum.SinQr)
            envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);
        else
        {
            envio = await e.EnvioEnTransportacionAsync(1);
            await RecogerAsync(db, Tramite(db), envio);
            lote = await EntregarAsync(db, Tramite(db), envio);
        }

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, via, [envio],
            token: via == ViaRecepcionTramiteEnum.Qr ? lote!.Token : null,
            codigo: via == ViaRecepcionTramiteEnum.Codigo ? lote!.Codigo : null,
            motivo: via == ViaRecepcionTramiteEnum.SinQr ? " Se le apagó el teléfono. " : null), Celular);

        Assert.True(r.IsSuccess, r.Error);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite);
        Assert.Equal(UsuarioSoporte, evento.UsuarioId);
        Assert.Equal(envio.EnvioId, evento.EnvioId);
        Assert.Equal(("10.1.2.9", "iPhone"), (evento.Ip, evento.Dispositivo));
        Assert.Equal((18.4861m, -69.9312m), (evento.Latitud!.Value, evento.Longitud!.Value));
        Assert.Equal(observacion, evento.Observaciones);
        var historial = await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId)
            .OrderByDescending(x => x.HistorialEstadoEnvioId).FirstAsync();
        Assert.Equal(e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId, historial.EstadoEnvioId);
        Assert.Equal(observacion, historial.Observaciones);
    }

    [Fact]
    public async Task Recibir_DosVeces_SegundaConflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var request = await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.Qr, [envio], token: lote.Token);
        var porPc = await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Desde la PC.");
        IUserContext otro = new FakeUserContextConNombre(Guid.NewGuid(), "Rosa Soporte", [RolTecnologia]);

        var primera = await Servicio(db).RecibirAsync(request, Celular);
        var segunda = await Servicio(db, usuario: otro).RecibirAsync(request, Celular);
        var tercera = await Servicio(db, usuario: otro).RecibirAsync(porPc, Pc);

        Assert.True(primera.IsSuccess, primera.Error);
        Assert.Equal(ErrorType.Conflict, segunda.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} ya lo confirmó {Pedro}.", segunda.Error);
        Assert.Equal(ErrorType.Conflict, tercera.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} ya lo confirmó {Pedro}.", tercera.Error);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite).ToListAsync());
        Assert.Single(await db.Recepciones.ToListAsync());
    }

    [Fact]
    public async Task Recibir_EnvioQueNuncaEstuvoPorConfirmar_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // Sigue en Transportación: nadie de Trámite lo lleva.
        var envio = await e.EnvioEnTransportacionAsync(1);

        var r = await Servicio(db).RecibirAsync(await TodoRecibidoAsync(db, ViaRecepcionTramiteEnum.SinQr, [envio], motivo: "Desde la PC."), Pc);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} ya no está por confirmar.", r.Error);
    }

    // ---------------------------------------------------------------------------------------------

    private static Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private static RecibirDeTramiteRequest Pedido(
        ViaRecepcionTramiteEnum via, Guid? token = null, string? codigo = null, string? motivo = null, params RecogerEnvioRequest[] envios) => new()
    {
        Envios = [.. envios], Via = via, Token = token, Codigo = codigo, Motivo = motivo
    };

    /// <summary>Los equipos indicados de un envío, todos recibidos.</summary>
    private static Task<RecibirDeTramiteRequest> TodosAsync(
        SistemaEnviosDbContext db, ViaRecepcionTramiteEnum via, Envio envio, IEnumerable<int> lineas, Guid? token) =>
        Task.FromResult(Pedido(via, token: token, envios: new RecogerEnvioRequest
        {
            EnvioId = envio.EnvioId,
            Equipos = [.. lineas.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
        }));

    /// <summary>Todos los equipos por verificar de cada envío (sin los ya faltantes), recibidos.</summary>
    internal static async Task<RecibirDeTramiteRequest> TodoRecibidoAsync(
        SistemaEnviosDbContext db, ViaRecepcionTramiteEnum via, Envio[] envios, Guid? token = null, string? codigo = null, string? motivo = null)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
        {
            var equipos = await db.EnvioEquipos
                .Where(x => x.EnvioId == envio.EnvioId
                    && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
                .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        }
        return Pedido(via, token, codigo, motivo, [.. lista]);
    }

    /// <summary>Pedro Soporte, de Tecnología (o el usuario indicado).</summary>
    internal static RecepcionTramiteService Servicio(SistemaEnviosDbContext db, TimeProvider? reloj = null, IUserContext? usuario = null,
        bool permitirEntregaPropia = false)
    {
        Perfiles(db);
        usuario ??= new FakeUserContextConNombre(UsuarioSoporte, Pedro, [RolTecnologia]);
        var alcance = AlcanceDePrueba.Crear(db, usuario);
        return new RecepcionTramiteService(db, usuario, alcance, reloj ?? TimeProvider.System, new RegistroCustodia(db),
            new CasoEquipoService(db, new UnitOfWork(db), usuario, alcance), new RecibirDeTramiteRequestValidator(),
            Options.Create(new RecepcionTramiteOpciones { PermitirConfirmarEntregaPropia = permitirEntregaPropia }),
            NullLogger<RecepcionTramiteService>.Instance);
    }
}
