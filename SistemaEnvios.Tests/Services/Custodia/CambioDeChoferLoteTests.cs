using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Tests.Security;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que completa el cambio de chofer: varios envíos a la vez (se dañó el camión con todo
/// dentro), el chofer nuevo que confirma con faltantes, el anterior que sigue viendo lo que
/// responde mientras el nuevo no confirma, y la vista de Transportación de lo que va en camino.
/// </summary>
public sealed class CambioDeChoferLoteTests
{
    [Fact]
    public async Task Lote_CambiaTodosLosEnvios()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EnCaminoAsync(e);
        var dos = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnLoteAsync(Lote(e.OtroChofer, uno, dos));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Count);
        var pendientes = await db.AsignacionesChofer.Where(x => x.Activa).ToListAsync();
        Assert.Equal(2, pendientes.Count);
        Assert.All(pendientes, x => Assert.Equal(e.OtroChofer.ChoferInternoId, x.ChoferInternoId));
        Assert.All(pendientes, x => Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, x.Resultado));
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(uno)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(dos)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Lote_UnoInvalido_NingunoCambia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bien = await EnCaminoAsync(e);
        var yaLlego = await EnCaminoAsync(e, EstadoEnvioCodigos.RecibidoPorTransportacion);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnLoteAsync(Lote(e.OtroChofer, bien, yaLlego));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains(yaLlego.NumeroEnvio, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(bien)).EstadoEnvio.Codigo);
        Assert.All(await db.AsignacionesChofer.ToListAsync(), x => Assert.Equal(e.Chofer.ChoferInternoId, x.ChoferInternoId));
        Assert.Empty(await db.Incidencias.ToListAsync());
    }

    [Fact]
    public async Task Lote_SinEnvios_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnLoteAsync(Lote(e.OtroChofer));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task Lote_PorLaFilial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Filial()).CambiarChoferEnLoteAsync(Lote(e.OtroChofer, envio));

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task ChoferAnterior_VeElEnvioEsperandoAlNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var mios = await Choferes(db, ChoferRamon()).ListarMisEnviosAsync();
        var puedeVerlo = await AlcanceDePrueba.Crear(db, ChoferRamon()).VerificarAsync(envio.EnvioId);

        var esperando = Assert.Single(mios.Value!.EsperandoOtroChofer);
        Assert.Equal(envio.EnvioId, esperando.EnvioId);
        Assert.Equal("José Encarnación", esperando.ChoferNuevo);
        Assert.True(puedeVerlo.IsSuccess, puedeVerlo.Error);
    }

    [Fact]
    public async Task ChoferAnterior_DejaDeVerloCuandoElNuevoConfirma()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        await ConfirmarAsync(db, cambio.Value!.TokenQr, envio.EnvioId, faltantes: 0);

        var mios = await Choferes(db, ChoferRamon()).ListarMisEnviosAsync();

        Assert.Empty(mios.Value!.EsperandoOtroChofer);
        Assert.True((await AlcanceDePrueba.Crear(db, ChoferRamon()).VerificarAsync(envio.EnvioId)).IsFailure);
    }

    [Fact]
    public async Task TraspasoConFaltante_CreaIncidenciaYContinua()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var (r, faltante) = await ConfirmarAsync(db, cambio.Value!.TokenQr, envio.EnvioId, faltantes: 1);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var incidencia = await db.Incidencias.SingleAsync(x => x.EnvioEquipoId == faltante.Single());
        Assert.Equal(TiposIncidencia.Faltante, incidencia.Tipo);
        Assert.Equal("Faltante detectado en el cambio de chofer. Último responsable: Ramón Castillo.", incidencia.Descripcion);
        Assert.Equal(EscenarioCustodia.UsuarioOtroChofer, incidencia.UsuarioCreacionId);
    }

    [Fact]
    public async Task ConfirmarConFaltante_FueraDeUnCambioDeChofer_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(Guid.NewGuid()))
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());
        Assert.True(entrega.IsSuccess, entrega.Error);
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();

        var r = await Choferes(db, ChoferRamon()).ConfirmarEntregaAsync(entrega.Value!.TokenQr, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = ids.Take(1).ToList(),
            EnvioEquipoIdsFaltantes = ids.Skip(1).ToList()
        }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Solo en un cambio de chofer se puede confirmar con faltantes.", r.Error);
    }

    [Fact]
    public async Task ConfirmarEnTraspaso_SinDecirQuePasaConUnEquipo_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();

        var r = await Choferes(db, ChoferJose()).ConfirmarEntregaAsync(cambio.Value!.TokenQr,
            new ConfirmarEntregaRequest { EnvioEquipoIds = ids.Take(1).ToList() }, Flota);

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task AbrirEntrega_EnUnCambioDeChofer_DiceQuienLaTraia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var cambio = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await Choferes(db, ChoferJose()).AbrirEntregaAsync(cambio.Value!.TokenQr, Flota, escaneado: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("Ramón Castillo", r.Value!.ChoferAnterior);
    }

    [Fact]
    public async Task AbrirEntrega_Normal_NoTraeChoferAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var entrega = await EntregaChoferServiceTests.Servicio(db, FakeUserContext.Global(Guid.NewGuid()))
            .EntregarAsync(envio.EnvioId, new EntregarAChoferRequest());

        var r = await Choferes(db, ChoferRamon()).AbrirEntregaAsync(entrega.Value!.TokenQr, Flota, escaneado: false);

        Assert.Null(r.Value!.ChoferAnterior);
    }

    [Fact]
    public async Task EquiposDeMiEnvio_SoloLosDelChoferQueLoLleva()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var mios = await Choferes(db, ChoferRamon()).ListarEquiposDeMiEnvioAsync(envio.EnvioId);
        var ajenos = await Choferes(db, ChoferJose()).ListarEquiposDeMiEnvioAsync(envio.EnvioId);

        Assert.True(mios.IsSuccess, mios.Error);
        Assert.Equal(2, mios.Value!.Count);
        Assert.Equal(ErrorType.NotFound, ajenos.ErrorType);
    }

    [Fact]
    public async Task EnviosEnRuta_ListaSoloLosQueEstanEnCamino()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var enTransito = await EnCaminoAsync(e);
        var conIncidencia = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).ReportarIncidenciaEnRutaAsync(conIncidencia.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = "Se rompió el radiador." });
        var enTraspaso = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(enTraspaso.EnvioId, Pedido(e.OtroChofer));
        await EnCaminoAsync(e, EstadoEnvioCodigos.RecibidoPorTransportacion);
        await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, privado: true);

        var r = await Entregas(db, Transportacion()).ListarEnRutaAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([enTransito.EnvioId, conIncidencia.EnvioId, enTraspaso.EnvioId], r.Value!.Select(x => x.EnvioId).Order());
        var incidencia = r.Value!.Single(x => x.EnvioId == conIncidencia.EnvioId);
        Assert.Equal("Se rompió el radiador.", incidencia.UltimaIncidencia);
        Assert.Equal(TiposIncidencia.Averia, incidencia.TipoUltimaIncidencia);
        var traspaso = r.Value!.Single(x => x.EnvioId == enTraspaso.EnvioId);
        Assert.Equal("Ramón Castillo", traspaso.ChoferActual);
        Assert.Equal("José Encarnación", traspaso.ChoferEnEspera);
        Assert.Equal(e.Chofer.ChoferInternoId, r.Value!.Single(x => x.EnvioId == enTransito.EnvioId).ChoferActualId);
    }

    [Fact]
    public async Task EnviosEnRuta_PorLaFilial_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Entregas(db, Filial()).ListarEnRutaAsync();

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    private static CambiarChoferEnLoteRequest Lote(ChoferInterno nuevo, params Envio[] envios) => new()
    {
        EnvioIds = envios.Select(x => x.EnvioId).ToList(),
        ChoferInternoId = nuevo.ChoferInternoId,
        Tipo = TiposIncidencia.Averia,
        Motivo = "Se dañó el camión en Bonao."
    };

    /// <summary>José confirma el traspaso marcando como faltantes los últimos <paramref name="faltantes"/> equipos.</summary>
    private static async Task<(Result Resultado, List<int> Faltantes)> ConfirmarAsync(
        SistemaEnvios.Infrastructure.Persistence.SistemaEnviosDbContext db, Guid token, int envioId, int faltantes)
    {
        var ids = await db.EnvioEquipos.Where(x => x.EnvioId == envioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.EnvioEquipoId).ToListAsync();
        var faltan = ids.TakeLast(faltantes).ToList();
        var r = await Choferes(db, ChoferJose()).ConfirmarEntregaAsync(token, new ConfirmarEntregaRequest
        {
            EnvioEquipoIds = ids.Except(faltan).ToList(),
            EnvioEquipoIdsFaltantes = faltan
        }, Flota);
        return (r, faltan);
    }

    private static Application.Interfaces.Security.IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");
}
