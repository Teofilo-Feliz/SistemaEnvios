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

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Trámite y Archivo recoge en Transportación, por lote, los envíos que van hacia Tecnología,
/// verificando cada equipo. Todo o nada: si un envío del lote no puede recogerse, no se recoge ninguno.
/// </summary>
public sealed class RecogidaTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string Ana = "Ana Mercedes Peña";
    private const string Luis = "Luis Almonte";
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Recoger_Lote_QuedanRecibidosPorTramite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(), await e.EnvioEnTransportacionAsync(2) };

        var r = await Servicio(db).RecogerAsync(await TodoRecibidoAsync(db, envios), Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value!.Recogidos);
        foreach (var envio in envios)
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var historial = await db.HistorialEstadosEnvio
            .Where(x => x.EstadoEnvioId == e.Estados[EstadoEnvioCodigos.RecibidoPorTramiteArchivo].EstadoEnvioId).ToListAsync();
        Assert.Equal(2, historial.Count);
        Assert.All(historial, x => Assert.Equal($"Recogido en Transportación por {Ana} (Trámite y Archivo).", x.Observaciones));
        // Se recoge en la sede, no en la filial de origen.
        Assert.All(historial, x => Assert.Equal(e.Tecnologia.UbicacionId, x.UbicacionId));
    }

    [Fact]
    public async Task Recoger_CreaTrasladoActivoConNombre()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        var reloj = new RelojDePrueba(new DateTime(2026, 11, 27, 14, 0, 0));

        await Servicio(db, reloj: reloj).RecogerAsync(await TodoRecibidoAsync(db, envio), Telefono);

        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.Equal(envio.EnvioId, traslado.EnvioId);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, traslado.UsuarioId);
        Assert.Equal(Ana, traslado.NombreUsuario);
        Assert.Equal(reloj.Ahora, traslado.FechaRecogida);
        Assert.Null(traslado.FechaEntrega);
        Assert.True(traslado.Activo);
    }

    [Fact]
    public async Task Recoger_RegistraEventoRecogida()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        var request = await TodoRecibidoConUbicacionAsync(db, [envio], 18.47m, -69.89m);

        await Servicio(db).RecogerAsync(request, Telefono);

        var evento = await db.EventosCustodia.SingleAsync();
        Assert.Equal(TiposEventoCustodia.RecogidaTramite, evento.Tipo);
        Assert.Equal(envio.EnvioId, evento.EnvioId);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, evento.UsuarioId);
        Assert.Equal(18.47m, evento.Latitud);
        Assert.Equal(-69.89m, evento.Longitud);
        Assert.Equal("iPhone", evento.Dispositivo);
        Assert.Equal("10.1.2.9", evento.Ip);
        // Sin faltantes no hay aviso a Transportación.
        Assert.Empty(await db.Notificaciones.ToListAsync());
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    [Fact]
    public async Task Recoger_Faltante_CreaIncidenciaYSigue()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(3);
        var equipos = await EquiposAsync(db, envio);
        var request = Lote(Envio(envio,
            (equipos[0], ResultadoRecogidaEquipoEnum.Recibido, null),
            (equipos[1], ResultadoRecogidaEquipoEnum.Falta, "  No estaba en el anaquel  "),
            (equipos[2], ResultadoRecogidaEquipoEnum.Recibido, null)));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.NumeroEnvio], r.Value!.Recogidos);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencia = await db.Incidencias.SingleAsync();
        Assert.Equal(TiposIncidencia.Faltante, incidencia.Tipo);
        Assert.Equal(equipos[1], incidencia.EnvioEquipoId);
        Assert.Equal(envio.EnvioId, incidencia.EnvioId);
        Assert.Null(incidencia.TransporteId);
        Assert.Equal("Falta al recoger en Transportación: No estaba en el anaquel", incidencia.Descripcion);
        Assert.Equal(EscenarioCustodia.UsuarioTramite, incidencia.UsuarioCreacionId);
        var tipos = await db.EventosCustodia.Select(x => x.Tipo).OrderBy(x => x).ToListAsync();
        Assert.Equal([TiposEventoCustodia.FaltanteEnRecogida, TiposEventoCustodia.RecogidaTramite], tipos);
        Assert.Single(await db.TrasladosTramite.Where(x => x.Activo).ToListAsync());
    }

    [Fact]
    public async Task Recoger_Danado_CreaIncidenciaDanoYSeLleva()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var equipos = await EquiposAsync(db, envio);
        var request = Lote(Envio(envio,
            (equipos[0], ResultadoRecogidaEquipoEnum.Danado, "Pantalla rota"),
            (equipos[1], ResultadoRecogidaEquipoEnum.Danado, "Sin tapa")));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        // Dañados, pero están: el envío se recoge con todos.
        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.NumeroEnvio], r.Value!.Recogidos);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencias = await db.Incidencias.OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(2, incidencias.Count);
        Assert.All(incidencias, x => Assert.Equal(TiposIncidencia.Dano, x.Tipo));
        Assert.Equal("Dañado al recoger en Transportación: Pantalla rota", incidencias[0].Descripcion);
        Assert.Equal(equipos[0], incidencias[0].EnvioEquipoId);
        Assert.True(await db.TrasladosTramite.AnyAsync(x => x.EnvioId == envio.EnvioId && x.Activo));
    }

    [Fact]
    public async Task Recoger_Faltante_AvisaATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(3);
        var equipos = await EquiposAsync(db, envio);
        var request = Lote(Envio(envio,
            (equipos[0], ResultadoRecogidaEquipoEnum.Falta, "No está"),
            (equipos[1], ResultadoRecogidaEquipoEnum.Danado, "Golpeado"),
            (equipos[2], ResultadoRecogidaEquipoEnum.Recibido, null)));

        await Servicio(db).RecogerAsync(request, Telefono);

        var aviso = await db.Notificaciones.SingleAsync();
        Assert.Equal(AvisosDeCustodia.TipoFaltanteEnRecogida, aviso.Tipo);
        Assert.Equal(AvisosDeCustodia.DestinoTransportacion, aviso.DestinatarioRol);
        Assert.Equal(envio.EnvioId, aviso.EnvioId);
        Assert.Equal("Equipos con problema al recoger", aviso.Titulo);
        Assert.Equal($"Trámite y Archivo recogió el envío {envio.NumeroEnvio}. Equipos con problema: 1 faltante y 1 dañado.", aviso.Mensaje);
    }

    [Fact]
    public async Task Recoger_Incompleto_SeLlevaConIncidenciaIncompleto()
    {
        // Caso real (ENV-2026-11-002047): el equipo está, pero le falta la fuente. Antes solo había
        // "Falta", que deja el envío sin recoger como si no estuviera el equipo.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var equipos = await EquiposAsync(db, envio);
        var request = Lote(Envio(envio, (equipos[0], ResultadoRecogidaEquipoEnum.Incompleto, "  Falta la fuente  ")));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.NumeroEnvio], r.Value!.Recogidos);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.True(await db.TrasladosTramite.AnyAsync(x => x.EnvioId == envio.EnvioId && x.Activo));
        var incidencia = await db.Incidencias.SingleAsync();
        Assert.Equal(TiposIncidencia.Incompleto, incidencia.Tipo);
        Assert.Equal(equipos[0], incidencia.EnvioEquipoId);
        Assert.Equal("Incompleto al recoger en Transportación: Falta la fuente", incidencia.Descripcion);
        // Transportación sabe que se recogió así; Tecnología no recibe el aviso de "sin equipos".
        var aviso = await db.Notificaciones.SingleAsync();
        Assert.Equal(AvisosDeCustodia.TipoFaltanteEnRecogida, aviso.Tipo);
        Assert.Equal($"Trámite y Archivo recogió el envío {envio.NumeroEnvio}. Equipos con problema: 1 incompleto.", aviso.Mensaje);
        var evento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.FaltanteEnRecogida);
        Assert.Equal($"{Ana} encontró equipos con problema al recoger en Transportación: 1 incompleto.", evento.Observaciones);
    }

    [Fact]
    public async Task Recoger_TodosFaltan_AvisoDiceQueSeRecogioConFaltantes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vacio = await e.EnvioEnTransportacionAsync(2);
        var delVacio = await EquiposAsync(db, vacio);

        await Servicio(db).RecogerAsync(Lote(Envio(vacio,
            (delVacio[0], ResultadoRecogidaEquipoEnum.Falta, "No está"), (delVacio[1], ResultadoRecogidaEquipoEnum.Falta, "Tampoco"))), Telefono);

        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoFaltanteEnRecogida);
        Assert.Equal($"Trámite y Archivo recogió el envío {vacio.NumeroEnvio}. Equipos con problema: 2 faltantes.", aviso.Mensaje);
    }

    /// <summary>
    /// Un faltante no detiene el envío, aunque falten todos: Trámite lo recoge, queda la incidencia
    /// y sigue hacia Tecnología.
    /// </summary>
    [Fact]
    public async Task Recoger_TodosFaltan_SeRecogeConLaIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var vacio = await e.EnvioEnTransportacionAsync(2);
        var completo = await e.EnvioEnTransportacionAsync(2);
        var delVacio = await EquiposAsync(db, vacio);
        var request = Lote(
            Envio(vacio, (delVacio[0], ResultadoRecogidaEquipoEnum.Falta, "No está"), (delVacio[1], ResultadoRecogidaEquipoEnum.Falta, "Tampoco")),
            await TodoRecibidoEnvioAsync(db, completo));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([vacio.NumeroEnvio, completo.NumeroEnvio], r.Value!.Recogidos);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(vacio)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(completo)).EstadoEnvio.Codigo);
        // El historial dice lo que faltó, y Trámite responde por el envío como por cualquier otro.
        Assert.Equal(2, await db.Incidencias.CountAsync(x => x.EnvioId == vacio.EnvioId && x.Tipo == TiposIncidencia.Faltante));
        Assert.True(await db.EventosCustodia.AnyAsync(x => x.EnvioId == vacio.EnvioId && x.Tipo == TiposEventoCustodia.FaltanteEnRecogida));
        Assert.True(await db.EventosCustodia.AnyAsync(x => x.EnvioId == vacio.EnvioId && x.Tipo == TiposEventoCustodia.RecogidaTramite));
        Assert.True(await db.Notificaciones.AnyAsync(x => x.EnvioId == vacio.EnvioId && x.Tipo == AvisosDeCustodia.TipoFaltanteEnRecogida));
        Assert.False(await db.Notificaciones.AnyAsync(x => x.Tipo == AvisosDeCustodia.TipoSinEquiposParaRecoger));
        Assert.True(await db.TrasladosTramite.AnyAsync(x => x.EnvioId == vacio.EnvioId && x.Activo));
        Assert.True(await db.TrasladosTramite.AnyAsync(x => x.EnvioId == completo.EnvioId && x.Activo));
    }

    [Fact]
    public async Task Recoger_DosUsuariosMismoEnvio_SegundoFalla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();
        var request = await TodoRecibidoAsync(db, envio);

        var primero = await Servicio(db).RecogerAsync(request, Telefono);
        db.ChangeTracker.Clear();
        var segundo = await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis).RecogerAsync(request, Telefono);

        Assert.True(primero.IsSuccess, primero.Error);
        Assert.True(segundo.IsFailure);
        Assert.Equal(ErrorType.Conflict, segundo.ErrorType);
        Assert.Equal($"El envío {envio.NumeroEnvio} no puede recogerse: ya lo recogió {Ana}.", segundo.Error);
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.Equal(EscenarioCustodia.UsuarioTramite, traslado.UsuarioId);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecogidaTramite).ToListAsync());
    }

    [Fact]
    public async Task Recoger_EquipoOmitido_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bueno = await e.EnvioEnTransportacionAsync(2);
        var incompleto = await e.EnvioEnTransportacionAsync(3);
        var equipos = await EquiposAsync(db, incompleto);
        var request = Lote(await TodoRecibidoEnvioAsync(db, bueno),
            Envio(incompleto, (equipos[0], ResultadoRecogidaEquipoEnum.Recibido, null), (equipos[1], ResultadoRecogidaEquipoEnum.Recibido, null)));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal($"El envío {incompleto.NumeroEnvio} no puede recogerse: faltan equipos por verificar.", r.Error);
        await NadaCambioAsync(db, e, bueno, incompleto);
    }

    [Fact]
    public async Task Recoger_EquipoRepetido_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var equipos = await EquiposAsync(db, envio);
        // Trae dos líneas, pero las dos son del mismo equipo: el otro quedó sin verificar.
        var request = Lote(Envio(envio,
            (equipos[0], ResultadoRecogidaEquipoEnum.Recibido, null),
            (equipos[0], ResultadoRecogidaEquipoEnum.Falta, "Repetido")));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.StartsWith($"El envío {envio.NumeroEnvio} no puede recogerse: ", r.Error);
        await NadaCambioAsync(db, e, envio);
    }

    [Fact]
    public async Task Recoger_EquipoDeOtroEnvio_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var otro = await e.EnvioEnTransportacionAsync(1);
        var equipos = await EquiposAsync(db, envio);
        var ajeno = (await EquiposAsync(db, otro))[0];
        var request = Lote(Envio(envio,
            (equipos[0], ResultadoRecogidaEquipoEnum.Recibido, null),
            (equipos[1], ResultadoRecogidaEquipoEnum.Recibido, null),
            (ajeno, ResultadoRecogidaEquipoEnum.Recibido, null)));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.StartsWith($"El envío {envio.NumeroEnvio} no puede recogerse: ", r.Error);
        await NadaCambioAsync(db, e, envio, otro);
    }

    [Fact]
    public async Task Recoger_EnvioEnTransito_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bueno = await e.EnvioEnTransportacionAsync(2);
        var enCamino = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var request = Lote(await TodoRecibidoEnvioAsync(db, bueno), await TodoRecibidoEnvioAsync(db, enCamino));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        // Fuera de su tramo no se le dice ni el número: solo el identificador que mandó.
        Assert.Equal($"El envío #{enCamino.EnvioId} no puede recogerse: no está en Transportación.", r.Error);
        await NadaCambioAsync(db, e, bueno);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(enCamino)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Recoger_EnvioPrivado_FallaTodoElLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bueno = await e.EnvioEnTransportacionAsync(2);
        var privado = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, privado: true);
        var request = Lote(await TodoRecibidoEnvioAsync(db, bueno), await TodoRecibidoEnvioAsync(db, privado));

        var r = await Servicio(db).RecogerAsync(request, Telefono);

        Assert.True(r.IsFailure);
        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal($"El envío #{privado.EnvioId} no puede recogerse: no está en Transportación.", r.Error);
        await NadaCambioAsync(db, e, bueno, privado);
    }

    [Fact]
    public async Task Recoger_ElementoNulo_Invalido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var request = new RecogerRequest { Envios = [(await TodoRecibidoEnvioAsync(db, envio)), null!] };
        var conEquipoNulo = new RecogerRequest
        {
            Envios = [new RecogerEnvioRequest { EnvioId = envio.EnvioId, Equipos = [null!] }]
        };

        var r = await Servicio(db).RecogerAsync(request, Telefono);
        var r2 = await Servicio(db).RecogerAsync(conEquipoNulo, Telefono);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(ErrorType.Validation, r2.ErrorType);
        await NadaCambioAsync(db, e, envio);
    }

    [Fact]
    public async Task Recoger_SinPerfilTramite_Prohibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);

        // La filial no opera (Global sí: Recoger_Global_Permitido).
        var r = await Servicio(db, rol: "Administrador de Filial").RecogerAsync(await TodoRecibidoAsync(db, envio), Telefono);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        await NadaCambioAsync(db, e, envio);
    }

    [Fact]
    public async Task Pendientes_PorRecogerYLlevoEncima()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var porRecoger = await e.EnvioEnTransportacionAsync(2);
        var vacio = await e.EnvioEnTransportacionAsync(1);
        var mio = await e.EnvioEnTransportacionAsync(3);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, privado: true);
        var delVacio = (await EquiposAsync(db, vacio))[0];
        var deMio = await EquiposAsync(db, mio);

        var recogida = await Servicio(db).RecogerAsync(Lote(
            Envio(vacio, (delVacio, ResultadoRecogidaEquipoEnum.Falta, "No está")),
            Envio(mio, (deMio[0], ResultadoRecogidaEquipoEnum.Recibido, null), (deMio[1], ResultadoRecogidaEquipoEnum.Danado, "Rayado"),
                (deMio[2], ResultadoRecogidaEquipoEnum.Recibido, null))), Telefono);
        Assert.True(recogida.IsSuccess, recogida.Error);
        Assert.True((await Servicio(db, EscenarioCustodia.UsuarioOtroTramite, Luis)
            .RecogerAsync(await TodoRecibidoAsync(db, deLuis), Telefono)).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var p = r.Value!;
        // El que se recogió con su único equipo faltante ya no está por recoger: lo lleva encima.
        Assert.Equal([porRecoger.EnvioId], p.PorRecoger.Select(x => x.EnvioId));
        var pendiente = p.PorRecoger.Single(x => x.EnvioId == porRecoger.EnvioId);
        Assert.Equal(0, pendiente.EquiposFaltantes);
        Assert.Equal(porRecoger.NumeroEnvio, pendiente.NumeroEnvio);
        Assert.Equal(e.Filial.Nombre, pendiente.Filial);
        Assert.Equal(2, pendiente.Equipos.Count);
        Assert.All(pendiente.Equipos, x => Assert.Equal("Laptop", x.TipoEquipo));
        Assert.All(pendiente.Equipos, x => Assert.False(x.ConIncidencia));
        Assert.All(pendiente.Equipos, x => Assert.NotNull(x.Etiqueta));

        Assert.Equal([vacio.EnvioId, mio.EnvioId], p.LlevoEncima.Select(x => x.EnvioId).Order());
        var sinNada = p.LlevoEncima.Single(x => x.EnvioId == vacio.EnvioId);
        Assert.Empty(sinNada.Equipos);
        Assert.Equal(1, sinNada.EquiposFaltantes);
        var encima = p.LlevoEncima.Single(x => x.EnvioId == mio.EnvioId);
        Assert.Equal(3, encima.Equipos.Count);
        Assert.True(encima.Equipos.Single(x => x.EnvioEquipoId == deMio[1]).ConIncidencia);
        Assert.Null(encima.LlevaNombre);

        var companero = Assert.Single(p.DeCompaneros);
        Assert.Equal(deLuis.EnvioId, companero.EnvioId);
        Assert.Equal(Luis, companero.LlevaNombre);
    }

    [Fact]
    public async Task Pendientes_Global_PuedeConsultar_FilialNo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);

        var global = await Servicio(db, rol: "Programador Senior").ObtenerPendientesAsync();
        var filial = await Servicio(db, rol: "Administrador de Filial").ObtenerPendientesAsync();

        Assert.True(global.IsSuccess, global.Error);
        Assert.Equal([envio.EnvioId], global.Value!.PorRecoger.Select(x => x.EnvioId));
        Assert.Empty(global.Value.LlevoEncima);
        Assert.Equal(ErrorType.Forbidden, filial.ErrorType);
    }

    private static async Task NadaCambioAsync(SistemaEnviosDbContext db, EscenarioCustodia e, params Envio[] envios)
    {
        db.ChangeTracker.Clear();
        foreach (var envio in envios)
            Assert.NotEqual(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.TrasladosTramite.ToListAsync());
        Assert.Empty(await db.EventosCustodia.ToListAsync());
        Assert.Empty(await db.Incidencias.ToListAsync());
        Assert.Empty(await db.Notificaciones.ToListAsync());
    }

    private static async Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private static RecogerEnvioRequest Envio(Envio envio, params (int Id, ResultadoRecogidaEquipoEnum Resultado, string? Comentario)[] equipos) => new()
    {
        EnvioId = envio.EnvioId,
        Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x.Id, Resultado = x.Resultado, Comentario = x.Comentario })]
    };

    private static async Task<RecogerEnvioRequest> TodoRecibidoEnvioAsync(SistemaEnviosDbContext db, Envio envio) =>
        Envio(envio, [.. (await EquiposAsync(db, envio)).Select(x => (x, ResultadoRecogidaEquipoEnum.Recibido, (string?)null))]);

    private static RecogerRequest Lote(params RecogerEnvioRequest[] envios) => new() { Envios = envios };

    private static Task<RecogerRequest> TodoRecibidoAsync(SistemaEnviosDbContext db, params Envio[] envios) =>
        TodoRecibidoConUbicacionAsync(db, envios, null, null);

    private static async Task<RecogerRequest> TodoRecibidoConUbicacionAsync(
        SistemaEnviosDbContext db, Envio[] envios, decimal? latitud, decimal? longitud)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios) lista.Add(await TodoRecibidoEnvioAsync(db, envio));
        return new RecogerRequest { Envios = lista, Latitud = latitud, Longitud = longitud };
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
