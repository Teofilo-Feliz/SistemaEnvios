using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// El superadministrador ajusta los tiempos de alertas y vencimientos sin desplegar: dentro del
/// rango que fija la base, y dejando constancia de cada cambio.
/// </summary>
public sealed class ParametrosSistemaServiceTests
{
    private static readonly Guid SuperAdmin = Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");

    [Fact]
    public async Task Actualizar_DentroDeRango_GuardaYRegistraHistorial()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.MinAlertaEscaneo, new ActualizarParametroRequest { Valor = 30 });

        Assert.True(r.IsSuccess, r.Error);
        var p = await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaEscaneo);
        Assert.Equal(30, p.Valor);
        Assert.Equal(SuperAdmin, p.UsuarioModificacionId);
        Assert.NotNull(p.FechaModificacion);
        var h = await db.ParametrosSistemaHistorial.SingleAsync();
        Assert.Equal((ParametrosSistemaCodigos.MinAlertaEscaneo, 15, 30, SuperAdmin), (h.Codigo, h.ValorAnterior, h.ValorNuevo, h.UsuarioId));
        Assert.Equal(30, await Servicio(db).ObtenerValorAsync(ParametrosSistemaCodigos.MinAlertaEscaneo));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(121)]
    public async Task Actualizar_FueraDeRango_ErrorConMensajeExacto(int valor)
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.MinAlertaEscaneo, new ActualizarParametroRequest { Valor = valor });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El valor debe estar entre 5 y 120 minutos.", r.Error);
        Assert.Equal(15, (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaEscaneo)).Valor);
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Fact]
    public async Task Actualizar_CodigoInexistente_NotFound()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ActualizarAsync("NO_EXISTE", new ActualizarParametroRequest { Valor = 10 });

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    [Fact]
    public async Task Actualizar_MismoValor_NoRegistraHistorial()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.MinAlertaEscaneo, new ActualizarParametroRequest { Valor = 15 });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(db.ParametrosSistemaHistorial);
        Assert.Null((await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaEscaneo)).FechaModificacion);
    }

    [Fact]
    public async Task ObtenerValor_CodigoInexistente_Lanza()
    {
        await using var db = await ContextoAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Servicio(db).ObtenerValorAsync("NO_EXISTE"));
    }

    [Fact]
    public async Task Listar_DiceQuienLoCambio()
    {
        await using var db = await ContextoAsync();
        db.UsuariosReferencia.Add(new UsuarioReferencia
        {
            UsuarioExternoId = SuperAdmin, NombreCompleto = "Ana Pérez", Activo = true, Origen = "AUTHMANAGER"
        });
        await db.SaveChangesAsync();
        await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.HorasAlertaRecepcionFilial, new ActualizarParametroRequest { Valor = 12 });

        var r = await Servicio(db).ListarAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(5, r.Value!.Count);
        var p = r.Value.Single(x => x.Codigo == ParametrosSistemaCodigos.HorasAlertaRecepcionFilial);
        Assert.Equal((12, "horas", 1, 72, "Ana Pérez"), (p.Valor, p.Unidad, p.Minimo, p.Maximo, p.ModificadoPor));
        Assert.Null(r.Value.Single(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaEscaneo).ModificadoPor);
    }

    [Fact]
    public async Task ParametroRetiradoEnLaBase_NoSeListaNiSeEdita()
    {
        await using var db = await ContextoAsync();
        // Como el parámetro en horas que reemplazaron los Códigos QR: el script lo deja inerte.
        db.ParametrosSistema.Add(Parametro("PARAMETRO_RETIRADO", 12, "horas", 1, 168));
        await db.SaveChangesAsync();

        var alertas = await Servicio(db).ListarAsync();
        var qr = await Servicio(db).ListarCodigosQrAsync();
        var cambio = await Servicio(db).ActualizarAsync("PARAMETRO_RETIRADO", new ActualizarParametroRequest { Valor = 6 });

        Assert.DoesNotContain(alertas.Value!, x => x.Codigo == "PARAMETRO_RETIRADO");
        Assert.DoesNotContain(qr.Value!, x => x.Codigo == "PARAMETRO_RETIRADO");
        Assert.Equal(ErrorType.NotFound, cambio.ErrorType);
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Fact]
    public async Task Listar_AlertasNoIncluyeLosCodigosQr()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ListarAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.DoesNotContain(r.Value!, x => ParametrosSistemaCodigos.DeCodigosQr.Contains(x.Codigo));
    }

    [Fact]
    public async Task ListarCodigosQr_LosCuatroEnMinutosEnElOrdenDelFlujo()
    {
        await using var db = await ContextoAsync();
        db.UsuariosReferencia.Add(new UsuarioReferencia
        {
            UsuarioExternoId = SuperAdmin, NombreCompleto = "Ana Pérez", Activo = true, Origen = "AUTHMANAGER"
        });
        await db.SaveChangesAsync();
        var cambio = await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.MinVencimientoCodigoSede, new ActualizarParametroRequest { Valor = 30 });
        Assert.True(cambio.IsSuccess, cambio.Error);

        var r = await Servicio(db).ListarCodigosQrAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(ParametrosSistemaCodigos.DeCodigosQr, r.Value!.Select(x => x.Codigo));
        Assert.All(r.Value!, x => Assert.Equal(("minutos", 5, 10080), (x.Unidad, x.Minimo, x.Maximo)));
        var sede = r.Value.Single(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoSede);
        Assert.Equal((30, "Ana Pérez"), (sede.Valor, sede.ModificadoPor));
        // Cambiar uno no toca a los otros.
        Assert.All(r.Value.Where(x => x != sede), x => Assert.Equal(1440, x.Valor));
    }

    [Fact]
    public async Task ActualizarCodigoQr_FueraDeRango_MensajeEnMinutos()
    {
        await using var db = await ContextoAsync();

        var r = await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.MinVencimientoQrChofer, new ActualizarParametroRequest { Valor = 10081 });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El valor debe estar entre 5 y 10080 minutos.", r.Error);
    }

    [Fact]
    public async Task ListarCodigosQr_SoloGlobal()
    {
        await using var db = await ContextoAsync();
        var sinPerfil = new FakeUserContext(null);

        var r = await new ParametrosSistemaService(db, new UnitOfWork(db), sinPerfil, AlcanceDePrueba.Crear(db, sinPerfil), TimeProvider.System)
            .ListarCodigosQrAsync();

        Assert.True(r.IsFailure);
    }

    /// <summary>
    /// Contexto con los parámetros de custodia: las alertas (20261105_CustodiaChofer.sql y Trámite y
    /// Archivo) y los tres vencimientos de la sección Códigos QR.
    /// </summary>
    internal static async Task<SistemaEnviosDbContext> ContextoAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        await SembrarAsync(db);
        return db;
    }

    internal static async Task SembrarAsync(SistemaEnviosDbContext db)
    {
        db.ParametrosSistema.AddRange(
            Parametro(ParametrosSistemaCodigos.MinAlertaEscaneo, 15, "minutos", 5, 120),
            // Sección Códigos QR (20261202_CodigosQrConfigurables.sql): 24 h cada uno, en minutos.
            Parametro(ParametrosSistemaCodigos.MinVencimientoQrChofer, 1440, "minutos", 5, 10080),
            Parametro(ParametrosSistemaCodigos.MinVencimientoCodigoSede, 1440, "minutos", 5, 10080),
            // La filial confirma la entrega del chofer (20261205_EntregaFilialConQr.sql).
            Parametro(ParametrosSistemaCodigos.MinVencimientoCodigoFilial, 1440, "minutos", 5, 10080),
            Parametro(ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, 1440, "minutos", 5, 10080),
            Parametro(ParametrosSistemaCodigos.HorasAlertaRecepcionFilial, 4, "horas", 1, 72),
            Parametro(ParametrosSistemaCodigos.MinIntervaloRevisionAlertas, 5, "minutos", 1, 30),
            Parametro(ParametrosSistemaCodigos.HorasAlertaRecogidaTramite, 4, "horas", 1, 72),
            Parametro(ParametrosSistemaCodigos.HorasAlertaTrasladoTramite, 2, "horas", 1, 72));
        await db.SaveChangesAsync();
    }

    private static ParametroSistema Parametro(string codigo, int valor, string unidad, int min, int max) =>
        new() { Codigo = codigo, Valor = valor, Unidad = unidad, Minimo = min, Maximo = max, Descripcion = codigo };

    private static ParametrosSistemaService Servicio(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), FakeUserContext.Global(SuperAdmin), AlcanceDePrueba.Crear(db, FakeUserContext.Global(SuperAdmin)), TimeProvider.System);
}
