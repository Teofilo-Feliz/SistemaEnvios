using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que hace el chofer desde su flota: ver sus envíos, abrir la entrega por QR, verificar
/// equipo por equipo y confirmar o rechazar. Solo el chofer asignado ve la entrega.
/// </summary>
public sealed class ChoferServiceTests
{
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android Chrome", 19.2221m, -70.5294m);

    /// <summary>
    /// El chofer se registra al pedir el perfil (inicio de sesión), no al abrir "Mis envíos": aquí
    /// ni siquiera quien entra con el permiso del chofer queda registrado.
    /// </summary>
    [Fact]
    public async Task MisEnvios_YaNoRegistraUsuarios()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var nuevo = Guid.NewGuid();

        var r = await Servicio(db, Chofer(nuevo, "Wilkin Rosario")).ListarMisEnviosAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Vinculado);
        Assert.False(await db.UsuariosReferencia.AnyAsync(x => x.UsuarioExternoId == nuevo));
    }

    /// <summary>
    /// Global ve la pantalla del chofer que elige, en solo consulta: lo mismo que el chofer, pero sin
    /// el QR ni el código, que son del chofer. Sin elegir, nada; y no queda registrado como chofer.
    /// </summary>
    [Fact]
    public async Task MisEnvios_Global_VeLaDelChoferElegidoSinSusQr()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var pendiente = await EntregarAsync(e);
        var enCamino = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, enCamino, e.Chofer, activa: true);
        var a = await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == enCamino.EnvioId && x.Activa);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await db.SaveChangesAsync();

        var sinElegir = await ServicioGlobal(db).ListarMisEnviosAsync();
        var deRamon = await ServicioGlobal(db).ListarMisEnviosAsync(e.Chofer.ChoferInternoId);
        var propia = await Servicio(db, ChoferRamon()).ListarMisEnviosAsync();

        Assert.False(sinElegir.Value!.Vinculado);
        Assert.True(deRamon.IsSuccess, deRamon.Error);
        Assert.True(deRamon.Value!.Vinculado);
        Assert.Equal(propia.Value!.PorConfirmar.Select(x => x.EnvioId), deRamon.Value.PorConfirmar.Select(x => x.EnvioId));
        Assert.Equal(pendiente.EnvioId, Assert.Single(deRamon.Value.PorConfirmar).EnvioId);
        Assert.Equal(Guid.Empty, deRamon.Value.PorConfirmar[0].TokenQr);
        Assert.Contains(enCamino.EnvioId, deRamon.Value.Grupos.SelectMany(g => g.Envios).Select(x => x.EnvioId));
        Assert.False(await db.UsuariosReferencia.AnyAsync(x => x.UsuarioExternoId == UsuarioGlobal));
    }

    [Fact]
    public async Task MisEnvios_ChoferPideOtroChofer_Prohibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db, ChoferRamon()).ListarMisEnviosAsync(e.Chofer.ChoferInternoId + 1);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task MisEnvios_AgrupaIdaEnTransportacionConLote_YVueltaPorFilialSinLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ida = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var vuelta = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial);
        var pendiente = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await Confirmada(e, ida);
        await Confirmada(e, vuelta);
        await AlcancePerfilChoferTests.AsignarAsync(e, pendiente, e.Chofer, activa: true);

        var r = await Servicio(db, ChoferRamon()).ListarMisEnviosAsync();

        Assert.True(r.Value!.Vinculado);
        Assert.Equal(pendiente.EnvioId, Assert.Single(r.Value.PorConfirmar).EnvioId);
        var transportacion = r.Value.Grupos.Single(x => x.Clave == "TRANSPORTACION");
        Assert.True(transportacion.PermiteLote);
        Assert.Equal("Transportación", transportacion.Destino);
        Assert.Equal(ida.EnvioId, Assert.Single(transportacion.Envios).EnvioId);
        var filial = r.Value.Grupos.Single(x => x.Clave != "TRANSPORTACION");
        Assert.True(filial.PermiteLote);
        Assert.Equal("Filial La Vega", filial.Destino);
        Assert.Equal(vuelta.EnvioId, Assert.Single(filial.Envios).EnvioId);
    }

    [Fact]
    public async Task Abrir_ChoferAsignado_DevuelveEquiposYRegistraEscaneo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);

        var r = await Servicio(db, ChoferRamon()).AbrirEntregaAsync(entrega.TokenQr, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Equipos.Count);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, r.Value.Resultado);
        var escaneo = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.Escaneo);
        Assert.Equal("10.1.2.3", escaneo.Ip);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, escaneo.UsuarioId);
        Assert.NotNull((await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
    }

    [Fact]
    public async Task Abrir_OtroUsuario_NotFoundYRegistraEscaneoNoAutorizado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);

        var r = await Servicio(db, Chofer(EscenarioCustodia.UsuarioOtroChofer, "José")).AbrirEntregaAsync(entrega.TokenQr, Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("La entrega no existe o no está asignada a ti.", r.Error);
        Assert.Null(r.Value);
        var intento = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado);
        Assert.Equal(EscenarioCustodia.UsuarioOtroChofer, intento.UsuarioId);
        Assert.Null((await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
    }

    [Fact]
    public async Task Abrir_TokenInexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db, ChoferRamon()).AbrirEntregaAsync(Guid.NewGuid(), Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    /// <summary>
    /// Abrir la entrega desde "Mis envíos" no es escanear el QR: no prueba que el chofer estuviera
    /// frente a quien entrega, y el escaneo es lo que deciden las alertas y el retiro declarado.
    /// </summary>
    [Fact]
    public async Task Abrir_DesdeLaLista_NoCuentaComoEscaneo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);

        var r = await Servicio(db, ChoferRamon()).AbrirEntregaAsync(entrega.TokenQr, Flota, escaneado: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.Escaneo));
        Assert.Null((await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
    }

    [Fact]
    public async Task Confirmar_SinEscanear_NoInventaElEscaneo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);

        Assert.True((await ConfirmarTodoAsync(db, entrega)).IsSuccess);

        Assert.Null((await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
    }

    [Fact]
    public async Task Confirmar_ChoferDesactivado_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        e.Chofer.Activo = false;
        await db.SaveChangesAsync();

        var r = await ConfirmarTodoAsync(db, entrega);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Fact]
    public async Task Abrir_SegundaVez_NoCambiaFechaPrimerEscaneo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        await Servicio(db, ChoferRamon()).AbrirEntregaAsync(entrega.TokenQr, Flota);
        var primera = (await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo;

        await Servicio(db, ChoferRamon()).AbrirEntregaAsync(entrega.TokenQr, Flota);

        Assert.Equal(primera, (await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
        Assert.Equal(2, await db.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.Escaneo));
    }

    [Fact]
    public async Task Abrir_AsignacionConfirmada_DevuelveResultado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, entrega);

        var r = await Servicio(db, ChoferRamon()).AbrirEntregaAsync(entrega.TokenQr, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, r.Value!.Resultado);
        // El QR ya se usó: solo dice cómo quedó, no vuelve a mostrar los equipos.
        Assert.Empty(r.Value.Equipos);
        // Volver a abrir una entrega ya confirmada no es un escaneo: no queda nada que recibir, y
        // contarlo ensuciaría el monitor (visto en QA con ENV-2026-11-001018).
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.Escaneo));
    }

    [Fact]
    public async Task Confirmar_TodosLosEquipos_QuedaEnTransitoConDosHistoriales()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var historialAntes = await db.HistorialEstadosEnvio.CountAsync();

        var r = await ConfirmarTodoAsync(db, entrega);

        Assert.True(r.IsSuccess, r.Error);
        var envio = await db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == entrega.EnvioId);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, envio.EstadoEnvio.Codigo);
        var nuevos = await db.HistorialEstadosEnvio.OrderBy(x => x.HistorialEstadoEnvioId).Skip(historialAntes).Select(x => x.EstadoEnvioId).ToListAsync();
        Assert.Equal([e.Estados[EstadoEnvioCodigos.RecibidoPorChofer].EstadoEnvioId, e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId], nuevos);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, asignacion.Resultado);
        Assert.Equal(TipoConfirmacionChoferEnum.Chofer, asignacion.TipoConfirmacion);
        Assert.True(asignacion.Activa);
        var interno = await db.TransportesInternos.SingleAsync();
        Assert.True(interno.EntregaConfirmada);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, interno.UsuarioConfirmacionId);
        var confirmacion = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.Confirmacion);
        Assert.Equal(19.2221m, confirmacion.Latitud);
    }

    [Fact]
    public async Task Confirmar_FaltaUnEquipo_ErrorDeValidacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var uno = await db.EnvioEquipos.Where(x => x.EnvioId == entrega.EnvioId).Select(x => x.EnvioEquipoId).FirstAsync();

        var r = await Servicio(db, ChoferRamon()).ConfirmarEntregaAsync(entrega.TokenQr, new ConfirmarEntregaRequest { EnvioEquipoIds = [uno] }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Debes verificar todos los equipos del envío.", r.Error);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Fact]
    public async Task Confirmar_ConListaDesactualizada_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var vistos = await db.EnvioEquipos.Where(x => x.EnvioId == entrega.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
        await e.AgregarEquipoAsync(await db.Envios.SingleAsync(x => x.EnvioId == entrega.EnvioId));

        var r = await Servicio(db, ChoferRamon()).ConfirmarEntregaAsync(entrega.TokenQr, new ConfirmarEntregaRequest { EnvioEquipoIds = vistos }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task Confirmar_DosVeces_LaSegundaFallaConConflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, entrega);
        var historial = await db.HistorialEstadosEnvio.CountAsync();

        var r = await ConfirmarTodoAsync(db, entrega);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(historial, await db.HistorialEstadosEnvio.CountAsync());
    }

    [Fact]
    public async Task Confirmar_OtroChofer_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == entrega.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();

        var r = await Servicio(db, Chofer(EscenarioCustodia.UsuarioOtroChofer, "José"))
            .ConfirmarEntregaAsync(entrega.TokenQr, new ConfirmarEntregaRequest { EnvioEquipoIds = ids }, Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Fact]
    public async Task Confirmar_TokenReemplazado_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var transporte = await db.Transportes.SingleAsync();
        await new TransporteService(db, new UnitOfWork(db), new CrearTransporteRequestValidator(), new ActualizarTransporteRequestValidator(),
                FakeUserContext.Global(EscenarioCustodia.UsuarioFilial), AlcanceDePrueba.Crear(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial)))
            .ActualizarAsync(new ActualizarTransporteRequest
            {
                TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoInterno.TipoTransporteId,
                ChoferInternoId = e.OtroChofer.ChoferInternoId
            });

        // Ramón ya no es el chofer de la entrega vigente, pero el token viejo sigue siendo suyo.
        var r = await ConfirmarTodoAsync(db, entrega);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Esta entrega fue reasignada a otro chofer.", r.Error);
    }

    [Fact]
    public async Task Rechazar_Ida_VuelveAEnFilial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);
        var falta = await db.EnvioEquipos.Include(x => x.Equipo).FirstAsync(x => x.EnvioId == entrega.EnvioId);

        var r = await Servicio(db, ChoferRamon()).RechazarEntregaAsync(entrega.TokenQr,
            new RechazarEntregaRequest { Motivo = "Falta la laptop de caja.", EnvioEquipoIdsFaltantes = [falta.EnvioEquipoId] }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await db.Envios.Include(x => x.EstadoEnvio).SingleAsync()).EstadoEnvio.Codigo);
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        Assert.Equal(ResultadoAsignacionChoferEnum.Rechazada, asignacion.Resultado);
        Assert.False(asignacion.Activa);
        Assert.Equal("Falta la laptop de caja.", asignacion.Motivo);
        var rechazo = await db.EventosCustodia.SingleAsync(x => x.Tipo == TiposEventoCustodia.Rechazo);
        Assert.Contains(falta.Equipo.CodigoActivo!, rechazo.Observaciones);
        // La entrega no ocurrió: el transporte no debe mostrar fecha de entrega.
        Assert.Null((await db.TransportesInternos.SingleAsync()).FechaEntregaTransportacion);
    }

    /// <summary>
    /// La pantalla principal es solo lo vigente: lo que debe confirmar y lo que tiene a su cargo.
    /// Lo rechazado no aparece ahí (visto en QA con ENV-2026-11-001019): va a su historial.
    /// </summary>
    [Fact]
    public async Task MisEnvios_SoloLoVigente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var aceptada = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, aceptada);
        var rechazada = await EntregarAsync(e);
        await Servicio(db, ChoferRamon()).RechazarEntregaAsync(rechazada.TokenQr,
            new RechazarEntregaRequest { Motivo = "Falta la fuente" }, Flota);

        var r = (await Servicio(db, ChoferRamon()).ListarMisEnviosAsync()).Value!;

        Assert.Equal([aceptada.EnvioId], r.Grupos.SelectMany(x => x.Envios).Select(x => x.EnvioId));
        Assert.Empty(r.PorConfirmar);
    }

    [Fact]
    public async Task Historial_DelDia_MuestraEntregadosYRechazadosConSuMotivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregada = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, entregada);
        await Servicio(db, ChoferRamon()).EntregarEnTransportacionAsync(
            new EntregaLoteRequest { EnvioIds = [entregada.EnvioId] }, Flota);
        // El tramo del chofer termina cuando Transportación confirma la entrega en la sede; aquí se
        // deja como lo deja esa confirmación.
        var tramo = await db.AsignacionesChofer.SingleAsync(x => x.EnvioId == entregada.EnvioId && x.Activa);
        tramo.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        tramo.Activa = false;
        tramo.FechaFin = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var rechazada = await EntregarAsync(e);
        await Servicio(db, ChoferRamon()).RechazarEntregaAsync(rechazada.TokenQr,
            new RechazarEntregaRequest { Motivo = "Falta la fuente" }, Flota);

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null, null);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Count);
        Assert.Equal(ResultadoAsignacionChoferEnum.Finalizada, r.Value.Single(x => x.EnvioId == entregada.EnvioId).Resultado);
        var cerrada = r.Value.Single(x => x.EnvioId == rechazada.EnvioId);
        Assert.Equal(ResultadoAsignacionChoferEnum.Rechazada, cerrada.Resultado);
        Assert.Equal("Falta la fuente", cerrada.Motivo);
    }

    /// <summary>
    /// Lo que entregó en la sede y Transportación aún no confirma sigue a su cargo: no es historial.
    /// </summary>
    [Fact]
    public async Task Historial_EntregadoEnSedeSinConfirmar_NoAparece()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregada = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, entregada);
        var r = await Servicio(db, ChoferRamon()).EntregarEnTransportacionAsync(
            new EntregaLoteRequest { EnvioIds = [entregada.EnvioId] }, Flota);
        Assert.True(r.IsSuccess, r.Error);

        Assert.Empty((await Servicio(db, ChoferRamon()).ListarHistorialAsync(null, null)).Value!);
        var lista = (await Servicio(db, ChoferRamon()).ListarMisEnviosAsync()).Value!;
        Assert.Equal([entregada.EnvioId], lista.Grupos.SelectMany(x => x.Envios).Select(x => x.EnvioId));
    }

    [Fact]
    public async Task Historial_NoIncluyeLoQueSigueASuCargo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var aceptada = await EntregarAsync(e);
        await ConfirmarTodoAsync(db, aceptada);

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null, null);

        Assert.Empty(r.Value!);
    }

    [Fact]
    public async Task Historial_OtroDia_NoMuestraLoDeHoy()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var rechazada = await EntregarAsync(e);
        await Servicio(db, ChoferRamon()).RechazarEntregaAsync(rechazada.TokenQr,
            new RechazarEntregaRequest { Motivo = "x" }, Flota);

        var haceTres = HoyRd().AddDays(-3);
        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(haceTres, haceTres);

        Assert.Empty(r.Value!);
    }

    [Fact]
    public async Task Historial_EntregaEnFilial_CuentaElDiaEnQueElChoferLaDejo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoEnFilial, DireccionEnvioEnum.HaciaFilial);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: false);
        // La dejó hace tres días; la filial la verificó hoy.
        var entregada = DateTime.UtcNow.AddDays(-3);
        a.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        a.FechaEntregaDestino = entregada;
        a.FechaFin = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var diaEntrega = DateOnly.FromDateTime(entregada.AddHours(-4));

        var hoy = await Servicio(db, ChoferRamon()).ListarHistorialAsync(HoyRd(), HoyRd());
        var ese = await Servicio(db, ChoferRamon()).ListarHistorialAsync(diaEntrega, diaEntrega);

        Assert.Empty(hoy.Value!);
        Assert.Equal(entregada, Assert.Single(ese.Value!).Fecha);
    }

    [Fact]
    public async Task Rechazar_Vuelta_VuelveAEnTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial);
        var entrega = (await EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial))
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest())).Value!;

        var r = await Servicio(db, ChoferRamon()).RechazarEntregaAsync(entrega.TokenQr,
            new RechazarEntregaRequest { Motivo = "No es mi ruta." }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Rechazar_SinMotivo_ErrorDeValidacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entrega = await EntregarAsync(e);

        var r = await Servicio(db, ChoferRamon()).RechazarEntregaAsync(entrega.TokenQr, new RechazarEntregaRequest { Motivo = "  " }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, (await db.AsignacionesChofer.SingleAsync()).Resultado);
    }

    [Fact]
    public async Task EntregarDeNuevo_DespuesDeRechazo_GeneraTokenNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var primera = await EntregarAsync(e);
        await Servicio(db, ChoferRamon()).RechazarEntregaAsync(primera.TokenQr, new RechazarEntregaRequest { Motivo = "Caja abierta." }, Flota);

        var segunda = await EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial))
            .EntregarAsync(primera.EnvioId, new EntregarAChoferRequest());

        Assert.True(segunda.IsSuccess, segunda.Error);
        Assert.NotEqual(primera.TokenQr, segunda.Value!.TokenQr);
    }

    /// <summary>
    /// Global supervisa: sin elegir chofer ve lo de todos —con el nombre de cada uno—; eligiendo uno,
    /// lo de ese. Antes se buscaba a sí mismo como chofer y no veía nada.
    /// </summary>
    [Fact]
    public async Task Historial_Global_VeElDeTodosYFiltraPorChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var otro = new ChoferInterno { NombreCompleto = "Pedro Núñez", NumeroEmpleado = "EMP-4102", Activo = true };
        db.ChoferesInternos.Add(otro);
        await db.SaveChangesAsync();
        var deRamon = await CerradaHoyAsync(e, e.Chofer);
        var dePedro = await CerradaHoyAsync(e, otro);

        var todos = await ServicioGlobal(db).ListarHistorialAsync(null, null, todos: true);
        var soloPedro = await ServicioGlobal(db).ListarHistorialAsync(null, null, otro.ChoferInternoId);

        Assert.True(todos.IsSuccess, todos.Error);
        Assert.Equal([(deRamon.EnvioId, "Ramón Castillo"), (dePedro.EnvioId, "Pedro Núñez")],
            todos.Value!.Select(x => (x.EnvioId, x.Chofer)).OrderBy(x => x.EnvioId));
        Assert.Equal(dePedro.EnvioId, Assert.Single(soloPedro.Value!).EnvioId);
    }

    [Fact]
    public async Task Historial_ChoferPideOtroChofer_Prohibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var otro = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null, null, e.Chofer.ChoferInternoId + 1);
        var propio = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null, null, e.Chofer.ChoferInternoId);

        Assert.Equal(ErrorType.Forbidden, otro.ErrorType);
        Assert.True(propio.IsSuccess, propio.Error);
    }

    [Fact]
    public async Task ChoferesDelHistorial_SoloGlobal_ActivosPrimero()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        db.ChoferesInternos.Add(new ChoferInterno { NombreCompleto = "Ana Baja", NumeroEmpleado = "EMP-4103", Activo = false });
        await db.SaveChangesAsync();

        var global = await ServicioGlobal(db).ListarChoferesDelHistorialAsync();
        var chofer = await Servicio(db, ChoferRamon()).ListarChoferesDelHistorialAsync();

        // El escenario ya trae a José Encarnación y a Ramón Castillo, activos.
        Assert.Equal(["José Encarnación", "Ramón Castillo", "Ana Baja"], global.Value!.Select(x => x.Nombre));
        Assert.Equal(ErrorType.Forbidden, chofer.ErrorType);
    }

    /// <summary>Desde–hasta: entra lo de cada día del rango, y nada de fuera.</summary>
    [Fact]
    public async Task Historial_Rango_IncluyeCadaDiaDelRango()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var hoy = await CerradaHoyAsync(e, e.Chofer);
        var haceDos = await CerradaHoyAsync(e, e.Chofer);
        haceDos.FechaFin = DateTime.UtcNow.AddDays(-2);
        var haceDiez = await CerradaHoyAsync(e, e.Chofer);
        haceDiez.FechaFin = DateTime.UtcNow.AddDays(-10);
        await db.SaveChangesAsync();

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(HoyRd().AddDays(-3), HoyRd());

        Assert.Equal([hoy.EnvioId, haceDos.EnvioId], r.Value!.Select(x => x.EnvioId).Order());
    }

    [Fact]
    public async Task Historial_RangoInvertidoOMuyLargo_Falla()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var invertido = await Servicio(db, ChoferRamon()).ListarHistorialAsync(HoyRd(), HoyRd().AddDays(-1));
        var largo = await Servicio(db, ChoferRamon()).ListarHistorialAsync(HoyRd().AddDays(-200), HoyRd());

        Assert.Equal(ErrorType.Validation, invertido.ErrorType);
        Assert.Equal(ErrorType.Validation, largo.ErrorType);
    }

    private static readonly Guid UsuarioGlobal = Guid.Parse("9e0b0000-0000-4000-8000-0000000000aa");

    private static DateOnly HoyRd() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-4));

    /// <summary>Una entrega que el chofer terminó hoy.</summary>
    private static async Task<AsignacionChofer> CerradaHoyAsync(EscenarioCustodia e, ChoferInterno chofer)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, chofer, activa: false);
        a.FechaFin = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        return a;
    }

    private static ChoferService ServicioGlobal(SistemaEnviosDbContext db)
    {
        var usuario = FakeUserContext.Global(UsuarioGlobal);
        return new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator(), AlcanceDePrueba.Crear(db, usuario));
    }

    /// <summary>
    /// Transportación administra la flota: como el superadministrador, ve la pantalla y el historial
    /// de cualquier chofer en solo consulta. Una filial, no.
    /// </summary>
    [Fact]
    public async Task Supervision_Transportacion_VeAlChofer_FilialNo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var pendiente = await EntregarAsync(e);
        var cerrada = await CerradaHoyAsync(e, e.Chofer);
        var transportacion = FakeUserContext.ConRoles(Guid.NewGuid(), "Encargado", 1, "Encargado Transportación");
        var filial = FakeUserContext.ConRoles(Guid.NewGuid(), "Administrador", 1, "Administrador de Filial");

        var pantalla = await ServicioCon(db, transportacion).ListarMisEnviosAsync(e.Chofer.ChoferInternoId);
        var historial = await ServicioCon(db, transportacion).ListarHistorialAsync(null, null, todos: true);
        var choferes = await ServicioCon(db, transportacion).ListarChoferesDelHistorialAsync();
        var deFilial = await ServicioCon(db, filial).ListarChoferesDelHistorialAsync();
        var historialFilial = await ServicioCon(db, filial).ListarHistorialAsync(null, null, todos: true);

        Assert.Equal(pendiente.EnvioId, Assert.Single(pantalla.Value!.PorConfirmar).EnvioId);
        Assert.Equal(Guid.Empty, pantalla.Value.PorConfirmar[0].TokenQr);
        Assert.Contains(cerrada.EnvioId, historial.Value!.Select(x => x.EnvioId));
        Assert.True(choferes.IsSuccess, choferes.Error);
        Assert.Equal(ErrorType.Forbidden, deFilial.ErrorType);
        Assert.Empty(historialFilial.Value!);
    }

    /// <summary>
    /// Un chofer vinculado cuyo perfil resuelve a Transportación (su posición cae ahí) ve SU pantalla
    /// y SU historial en el teléfono, no la supervisión. Pasó en QA: "Tu usuario aún no está
    /// vinculado a un chofer" con el chofer vinculado.
    /// </summary>
    [Fact]
    public async Task ChoferVinculadoConPerfilTransportacion_VeLoSuyo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var usuarioId = Guid.NewGuid();
        var amatos = new ChoferInterno { NombreCompleto = "Luis Amatos", NumeroEmpleado = "EMP-4110", Activo = true, UsuarioId = usuarioId };
        db.ChoferesInternos.Add(amatos);
        await db.SaveChangesAsync();
        var pendiente = await AlcancePerfilChoferTests.AsignarAsync(e, await e.EnvioAsync(EstadoEnvioCodigos.EnFilial), amatos, activa: true);
        var suya = await CerradaHoyAsync(e, amatos);
        var ajena = await CerradaHoyAsync(e, e.Chofer);
        var usuario = FakeUserContext.ConRoles(usuarioId, "Chofer", 1, "Encargado Transportación");

        var pantalla = await ServicioCon(db, usuario).ListarMisEnviosAsync();
        var historial = await ServicioCon(db, usuario).ListarHistorialAsync(null, null);

        Assert.True(pantalla.Value!.Vinculado);
        Assert.Equal(pendiente.EnvioId, Assert.Single(pantalla.Value.PorConfirmar).EnvioId);
        Assert.NotEqual(Guid.Empty, pantalla.Value.PorConfirmar[0].TokenQr);
        Assert.Equal(suya.EnvioId, Assert.Single(historial.Value!).EnvioId);
        Assert.DoesNotContain(ajena.EnvioId, historial.Value!.Select(x => x.EnvioId));
    }

    private static ChoferService ServicioCon(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator(), AlcanceDePrueba.Crear(db, usuario));

    private static ChoferService Servicio(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());

    private static IUserContext ChoferRamon() => Chofer(EscenarioCustodia.UsuarioChofer, "Ramón Castillo");

    private static IUserContext Chofer(Guid usuario, string nombre) =>
        new FakeUserContextConNombre(usuario, nombre, ["Chofer"], [PermissionNames.TransportesChofer]);

    private static async Task<EntregaChoferEstadoResponse> EntregarAsync(EscenarioCustodia e)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var r = await EntregaChoferServiceTests.Servicio(e.Db, FakeUserContext.Global(EscenarioCustodia.UsuarioFilial))
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static async Task<Result> ConfirmarTodoAsync(SistemaEnviosDbContext db, EntregaChoferEstadoResponse entrega)
    {
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == entrega.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
        return await Servicio(db, ChoferRamon()).ConfirmarEntregaAsync(entrega.TokenQr, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = ids, Latitud = Flota.Latitud, Longitud = Flota.Longitud
        }, Flota);
    }

    private static async Task Confirmada(EscenarioCustodia e, Domain.Entities.Envio envio)
    {
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        await e.Db.SaveChangesAsync();
    }
}

/// <summary>FakeUserContext con nombre, para probar el registro del usuario chofer.</summary>
internal sealed class FakeUserContextConNombre(
    Guid usuario, string nombre, IReadOnlyCollection<string> roles, IReadOnlyCollection<string>? permisos = null,
    string? codigo = null, string? posicion = null) : IUserContext
{
    public bool IsAuthenticated => true;
    public Guid? UserId => usuario;
    public string? Subject => usuario.ToString();
    public string? Email => null;
    public string? Name => nombre;
    public string? Position => posicion ?? "Chofer";
    public string? EmployeeCode => codigo;
    public string? Affiliate => null;
    public int? AffiliateId => null;
    public IReadOnlyCollection<string> Roles => roles;
    public IReadOnlyCollection<string> Permissions => permisos ?? [];
}
