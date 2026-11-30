using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Domain.Constants;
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

    [Fact]
    public async Task MisEnvios_UsuarioNuevo_LoRegistraComoChoferNoVinculado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var nuevo = Guid.NewGuid();

        var r = await Servicio(db, Chofer(nuevo, "Wilkin Rosario")).ListarMisEnviosAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Vinculado);
        var registrado = await db.UsuariosReferencia.SingleAsync(x => x.UsuarioExternoId == nuevo);
        Assert.True(registrado.EsChofer);
        Assert.Equal("Wilkin Rosario", registrado.NombreCompleto);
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
        Assert.False(filial.PermiteLote);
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

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null);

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

        Assert.Empty((await Servicio(db, ChoferRamon()).ListarHistorialAsync(null)).Value!);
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

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null);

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

        var r = await Servicio(db, ChoferRamon()).ListarHistorialAsync(
            DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-4)).AddDays(-3));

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

        var hoy = await Servicio(db, ChoferRamon()).ListarHistorialAsync(null);
        var ese = await Servicio(db, ChoferRamon()).ListarHistorialAsync(diaEntrega);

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

    private static ChoferService Servicio(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());

    private static IUserContext ChoferRamon() => Chofer(EscenarioCustodia.UsuarioChofer, "Ramón Castillo");

    private static IUserContext Chofer(Guid usuario, string nombre) =>
        new FakeUserContextConNombre(usuario, nombre, ["Chofer"]);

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
internal sealed class FakeUserContextConNombre(Guid usuario, string nombre, IReadOnlyCollection<string> roles) : IUserContext
{
    public bool IsAuthenticated => true;
    public Guid? UserId => usuario;
    public string? Subject => usuario.ToString();
    public string? Email => null;
    public string? Name => nombre;
    public string? Position => "Chofer";
    public string? Affiliate => null;
    public int? AffiliateId => null;
    public IReadOnlyCollection<string> Roles => roles;
    public IReadOnlyCollection<string> Permissions => [];
}
