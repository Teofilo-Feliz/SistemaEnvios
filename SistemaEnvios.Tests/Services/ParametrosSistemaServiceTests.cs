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
        await Servicio(db).ActualizarAsync(ParametrosSistemaCodigos.HorasVencimientoQr, new ActualizarParametroRequest { Valor = 12 });

        var r = await Servicio(db).ListarAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(6, r.Value!.Count);
        var p = r.Value.Single(x => x.Codigo == ParametrosSistemaCodigos.HorasVencimientoQr);
        Assert.Equal((12, "horas", 1, 168, "Ana Pérez"), (p.Valor, p.Unidad, p.Minimo, p.Maximo, p.ModificadoPor));
        Assert.Null(r.Value.Single(x => x.Codigo == ParametrosSistemaCodigos.MinAlertaEscaneo).ModificadoPor);
    }

    /// <summary>Contexto con los parámetros de custodia (los cuatro de 20261105_CustodiaChofer.sql y los dos de Trámite y Archivo).</summary>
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
            Parametro(ParametrosSistemaCodigos.HorasVencimientoQr, 24, "horas", 1, 168),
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
