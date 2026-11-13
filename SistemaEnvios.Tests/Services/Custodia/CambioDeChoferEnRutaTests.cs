using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Algo pasa en el camino y Transportación le pasa el envío a otro chofer. El chofer no decide:
/// solo Transportación. Queda la incidencia, el chofer nuevo confirma que tiene los equipos y,
/// mientras no confirme, responde el anterior. Si el nuevo no lo recibe, vuelve al anterior.
/// </summary>
public sealed class CambioDeChoferEnRutaTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000009");
    internal static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);

    [Fact]
    public async Task Cambiar_EnTransito_QuedaPendienteParaElNuevoYReemplazaAlAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var anterior = await db.AsignacionesChofer.SingleAsync(x => x.ChoferInternoId == e.Chofer.ChoferInternoId);
        Assert.False(anterior.Activa);
        Assert.Equal(ResultadoAsignacionChoferEnum.Reemplazada, anterior.Resultado);
        var nueva = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.OtroChofer.ChoferInternoId, nueva.ChoferInternoId);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, nueva.Resultado);
        Assert.Equal(e.Chofer.ChoferInternoId, nueva.EntregadoPorChoferInternoId);
        Assert.Equal(e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion].EstadoEnvioId, nueva.EstadoOrigenId);
        Assert.Equal(nueva.TokenQr, r.Value!.TokenQr);
    }

    [Fact]
    public async Task Cambiar_RegistraLaIncidenciaYPasaPorElEstadoDeIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var incidencia = await db.Incidencias.SingleAsync();
        Assert.Equal(TiposIncidencia.Averia, incidencia.Tipo);
        Assert.Contains("Se dañó el camión", incidencia.Descripcion);
        Assert.NotNull(incidencia.TransporteId);
        Assert.Null(incidencia.EnvioEquipoId);
        Assert.All(await db.AsignacionesChofer.ToListAsync(), x => Assert.Equal(incidencia.IncidenciaId, x.IncidenciaId));
        var pasos = await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId)
            .OrderBy(x => x.HistorialEstadoEnvioId).Select(x => x.EstadoEnvioId).ToListAsync();
        Assert.Equal([e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion].EstadoEnvioId,
            e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId], pasos);
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.Transbordo).ToListAsync());
    }

    [Fact]
    public async Task Cambiar_ElTransporteSigueConElAnteriorHastaQueElNuevoConfirme()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(e.Chofer.ChoferInternoId, (await db.TransportesInternos.SingleAsync()).ChoferInternoId);
    }

    [Fact]
    public async Task Cambiar_DesdeIncidencia_TambienSePuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, EstadoEnvioCodigos.IncidenciaEnTransportacion);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Cambiar_AlMismoChofer_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.Chofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El nuevo chofer debe ser distinto del actual.", r.Error);
    }

    [Fact]
    public async Task Cambiar_ChoferSinUsuario_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var sinUsuario = new ChoferInterno { NombreCompleto = "Pedro Sin Cuenta", NumeroEmpleado = "EMP-9", Activo = true };
        db.ChoferesInternos.Add(sinUsuario);
        await db.SaveChangesAsync();

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(sinUsuario));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Contains("no tiene usuario vinculado", r.Error);
    }

    [Theory]
    [InlineData("", "Se dañó", "Seleccione el tipo de incidencia.")]
    [InlineData("FALTANTE", "Se dañó", "Seleccione el tipo de incidencia.")]
    [InlineData("AVERIA", "  ", "Indique el motivo del cambio de chofer.")]
    public async Task Cambiar_DatosIncompletos_Validacion(string tipo, string motivo, string error)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId,
            new CambiarChoferEnRutaRequest { ChoferInternoId = e.OtroChofer.ChoferInternoId, Tipo = tipo, Motivo = motivo });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(error, r.Error);
    }

    [Fact]
    public async Task Cambiar_Filial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var filial = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Entregas(db, filial).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Cambiar_Chofer_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, ChoferRamon()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Theory]
    [InlineData(EstadoEnvioCodigos.PendienteRecepcionFilial)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTransportacion)]
    public async Task Cambiar_EnvioQueYaNoEstaEnCamino_Conflicto(string estado)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, estado);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task ElNuevoLoVeEnPorConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var mios = await Choferes(db, ChoferJose()).ListarMisEnviosAsync();

        Assert.Equal(envio.EnvioId, Assert.Single(mios.Value!.PorConfirmar).EnvioId);
    }

    [Fact]
    public async Task ConfirmaElNuevo_SigueEnTransitoYElTransporteQuedaConEl()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await ConfirmarTodoAsync(db, cambio.Value!.TokenQr, envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var interno = await db.TransportesInternos.SingleAsync();
        Assert.Equal(e.OtroChofer.ChoferInternoId, interno.ChoferInternoId);
        Assert.Equal("José Encarnación", interno.NombreChoferAlMomento);
        Assert.Equal("EMP-4102", interno.NumeroEmpleadoAlMomento);
    }

    [Fact]
    public async Task RechazaElNuevo_VuelveAlAnteriorConIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await Choferes(db, ChoferJose()).RechazarEntregaAsync(cambio.Value!.TokenQr,
            new RechazarEntregaRequest { Motivo = "No estoy en esa ruta." }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.ChoferInternoId);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, activa.Resultado);
        Assert.Null(activa.FechaFin);
        var deRamon = await Choferes(db, ChoferRamon()).ListarMisEnviosAsync();
        Assert.Contains(deRamon.Value!.Grupos.SelectMany(x => x.Envios), x => x.EnvioId == envio.EnvioId);
    }

    /// <summary>
    /// El nuevo no aparece y Transportación vuelve a cambiarlo desde el panel antes de que confirme.
    /// Sigue siendo un cambio en ruta: el que responde es el chofer original, y si el tercero no
    /// lo recibe, vuelve a él.
    /// </summary>
    [Fact]
    public async Task OtroCambioAntesDeConfirmar_ConservaAlChoferOriginal()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var tercero = new ChoferInterno
        { NombreCompleto = "Luis Tercero", NumeroEmpleado = "EMP-4103", Activo = true, UsuarioId = Guid.NewGuid() };
        db.ChoferesInternos.Add(tercero);
        await db.SaveChangesAsync();
        var transporte = await db.Transportes.SingleAsync();

        var r = await new TransporteService(db, new UnitOfWork(db), new CrearTransporteRequestValidator(),
                new ActualizarTransporteRequestValidator(), Transportacion(), AlcanceDePrueba.Crear(db, Transportacion()))
            .ActualizarAsync(new ActualizarTransporteRequest
            {
                TransporteId = transporte.TransporteId,
                TipoTransporteId = e.TipoInterno.TipoTransporteId,
                ChoferInternoId = tercero.ChoferInternoId
            });

        Assert.True(r.IsSuccess, r.Error);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(tercero.ChoferInternoId, activa.ChoferInternoId);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.EntregadoPorChoferInternoId);
        Assert.Equal(e.Chofer.ChoferInternoId, (await db.TransportesInternos.SingleAsync()).ChoferInternoId);
    }

    /// <summary>
    /// En un envío de ida la filial alcanza el envío, pero el cambio en ruta lo decidió
    /// Transportación: la filial no puede reemplazar al chofer elegido desde el panel del QR.
    /// </summary>
    [Fact]
    public async Task OtroCambioAntesDeConfirmar_PorLaFilial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var filial = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");
        var transporte = await db.Transportes.SingleAsync();

        var r = await new TransporteService(db, new UnitOfWork(db), new CrearTransporteRequestValidator(),
                new ActualizarTransporteRequestValidator(), filial, AlcanceDePrueba.Crear(db, filial))
            .ActualizarAsync(new ActualizarTransporteRequest
            {
                TransporteId = transporte.TransporteId,
                TipoTransporteId = e.TipoInterno.TipoTransporteId,
                ChoferInternoId = e.Chofer.ChoferInternoId
            });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal(e.OtroChofer.ChoferInternoId, (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).ChoferInternoId);
    }

    [Fact]
    public async Task Estado_InformaQueEsUnCambioEnRuta()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await Entregas(db, Transportacion()).ObtenerEstadoAsync(envio.EnvioId);

        Assert.Equal(e.Chofer.ChoferInternoId, r.Value!.EntregadoPorChoferInternoId);
    }

    /// <summary>
    /// Si falta una de las transiciones, el cambio no puede quedar a medias: el chofer anterior
    /// reemplazado y nadie con el envío. No se toca nada.
    /// </summary>
    [Fact]
    public async Task Cambiar_SinLaTransicionAEntregadoAChofer_NoTocaNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var transicion = await db.TransicionesEstadoEnvio.SingleAsync(x =>
            x.EstadoOrigenId == e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion].EstadoEnvioId
            && x.EstadoDestinoId == e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId);
        transicion.Activo = false;
        await db.SaveChangesAsync();

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.ChoferInternoId);
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    /// <summary>
    /// Si el nuevo no lo recibe, el envío no está "devuelto": lo sigue teniendo el anterior.
    /// </summary>
    [Fact]
    public async Task RechazaElNuevo_NoSeMarcaComoDevuelto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        await Choferes(db, ChoferJose()).RechazarEntregaAsync(cambio.Value!.TokenQr,
            new RechazarEntregaRequest { Motivo = "No estoy en esa ruta." }, Flota);

        var lista = await DevolucionPorChoferTests.Envios(db).ConsultarAsync(
            new Application.DTOs.Envios.ConsultarEnviosRequest { PageSize = 50 });

        var fila = lista.Value!.Items.Single(x => x.EnvioId == envio.EnvioId);
        Assert.False(fila.DevueltoPorChofer);
        Assert.True(fila.ChoferACargo);
    }

    [Fact]
    public async Task Continuar_ConElMismoChofer_VuelveATransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, EstadoEnvioCodigos.IncidenciaEnTransportacion);

        var r = await Entregas(db, Transportacion()).ContinuarEnRutaAsync(envio.EnvioId,
            new ContinuarEnRutaRequest { Motivo = "Ya repararon el camión." });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Equal(e.Chofer.ChoferInternoId, (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).ChoferInternoId);
    }

    [Fact]
    public async Task Continuar_SinIncidencia_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).ContinuarEnRutaAsync(envio.EnvioId,
            new ContinuarEnRutaRequest { Motivo = "x" });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Continuar_Filial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, EstadoEnvioCodigos.IncidenciaEnTransportacion);
        var filial = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Entregas(db, filial).ContinuarEnRutaAsync(envio.EnvioId, new ContinuarEnRutaRequest { Motivo = "x" });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    /// <summary>Envío confirmado por Ramón (el chofer A), en el estado indicado.</summary>
    internal static async Task<Envio> EnCaminoAsync(EscenarioCustodia e, string estado = EstadoEnvioCodigos.EnTransito)
    {
        var envio = await e.EnvioAsync(estado);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        a.FechaConfirmacion = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    internal static CambiarChoferEnRutaRequest Pedido(ChoferInterno nuevo) => new()
    {
        ChoferInternoId = nuevo.ChoferInternoId,
        Tipo = TiposIncidencia.Averia,
        Motivo = "Se dañó el camión en Bonao."
    };

    private static async Task<Result> ConfirmarTodoAsync(SistemaEnviosDbContext db, Guid token, int envioId)
    {
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envioId).Select(x => x.EnvioEquipoId).ToListAsync();
        return await Choferes(db, ChoferJose()).ConfirmarEntregaAsync(token,
            new ConfirmarEntregaRequest { EnvioEquipoIds = ids }, Flota);
    }

    [Fact]
    public async Task Cambiar_ATuPropioChofer_SeRechaza()
    {
        // Quien hace el cambio no puede ser el chofer que va a recibir: confirmaría su propia entrega.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var elOtroChofer = FakeUserContext.ConRoles(EscenarioCustodia.UsuarioOtroChofer, "Encargado Transportación", 30,
            "Encargado Transportación");

        var r = await Entregas(db, elOtroChofer).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains("usted mismo", r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    internal static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    internal static IUserContext ChoferRamon() =>
        new FakeUserContextConNombre(EscenarioCustodia.UsuarioChofer, "Ramón Castillo", ["Chofer"]);

    internal static IUserContext ChoferJose() =>
        new FakeUserContextConNombre(EscenarioCustodia.UsuarioOtroChofer, "José Encarnación", ["Chofer"]);

    internal static EntregaChoferService Entregas(SistemaEnviosDbContext db, IUserContext usuario) =>
        EntregaChoferServiceTests.Servicio(db, usuario);

    internal static ChoferService Choferes(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
