using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Tests.Persistence;

/// <summary>
/// QR de un solo uso (20261204_QrDeUnSoloUso.sql): quién tomó el lote, su nombre y cuándo, en las
/// filas del lote de la sede (AsignacionesChofer) y de Tecnología (TrasladosTramite), más la
/// RowVersion de los traslados para que dos tomas a la vez no se pisen.
/// </summary>
public sealed class QrDeUnSoloUsoModeloTests
{
    [Fact]
    public void AsignacionChofer_ColumnasDeEscaneo_Mapeadas()
    {
        var asignacion = Tipo<AsignacionChofer>();

        var porUsuario = asignacion.FindProperty(nameof(AsignacionChofer.EscaneoSedePorUsuarioId));
        Assert.NotNull(porUsuario);
        Assert.Equal(typeof(Guid?), porUsuario.ClrType);
        Assert.True(porUsuario.IsNullable);

        var nombre = asignacion.FindProperty(nameof(AsignacionChofer.NombreEscaneoSede));
        Assert.NotNull(nombre);
        Assert.Equal(typeof(string), nombre.ClrType);
        Assert.True(nombre.IsNullable);
        Assert.Equal(200, nombre.GetMaxLength());

        var fecha = asignacion.FindProperty(nameof(AsignacionChofer.FechaEscaneoSede));
        Assert.NotNull(fecha);
        Assert.Equal(typeof(DateTime?), fecha.ClrType);
        Assert.True(fecha.IsNullable);
    }

    [Fact]
    public void TrasladoTramite_ColumnasDeEscaneoYRowVersion_Mapeadas()
    {
        var traslado = Tipo<TrasladoTramite>();

        var porUsuario = traslado.FindProperty(nameof(TrasladoTramite.EscaneoEntregaPorUsuarioId));
        Assert.NotNull(porUsuario);
        Assert.Equal(typeof(Guid?), porUsuario.ClrType);
        Assert.True(porUsuario.IsNullable);

        var nombre = traslado.FindProperty(nameof(TrasladoTramite.NombreEscaneoEntrega));
        Assert.NotNull(nombre);
        Assert.Equal(typeof(string), nombre.ClrType);
        Assert.True(nombre.IsNullable);
        Assert.Equal(200, nombre.GetMaxLength());

        var fecha = traslado.FindProperty(nameof(TrasladoTramite.FechaEscaneoEntrega));
        Assert.NotNull(fecha);
        Assert.Equal(typeof(DateTime?), fecha.ClrType);
        Assert.True(fecha.IsNullable);

        var version = traslado.FindProperty(nameof(TrasladoTramite.RowVersion));
        Assert.NotNull(version);
        Assert.Equal(typeof(byte[]), version.ClrType);
        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
    }

    [Fact]
    public void TiposEvento_Nuevos_ConSusCodigos()
    {
        Assert.Equal("ESCANEO_SEDE", TiposEventoCustodia.EscaneoSede);
        Assert.Equal("ESCANEO_TECNOLOGIA", TiposEventoCustodia.EscaneoTecnologia);
        Assert.Equal("ESCANEO_LIBERADO", TiposEventoCustodia.EscaneoLiberado);
        // EventosCustodia.Tipo es NVARCHAR(40).
        Assert.All([TiposEventoCustodia.EscaneoSede, TiposEventoCustodia.EscaneoTecnologia, TiposEventoCustodia.EscaneoLiberado],
            t =>
            {
                Assert.True(t.Length <= 40);
                Assert.True(TiposEventoCustodia.Titulos.ContainsKey(t));
            });
    }

    [Fact]
    public void EscaneoQr_Mensaje() =>
        Assert.Equal("Ya lo está recibiendo Ana Pérez.", EscaneoQr.YaLoEstaRecibiendo("Ana Pérez"));

    [Fact]
    public void EstadoEntregaQr_ValoresYDto()
    {
        Assert.Equal(1, (int)EstadoEntregaQrEnum.Esperando);
        Assert.Equal(2, (int)EstadoEntregaQrEnum.Escaneado);
        Assert.Equal(3, (int)EstadoEntregaQrEnum.Confirmado);
        Assert.Equal(4, (int)EstadoEntregaQrEnum.Vencido);

        var fecha = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        var estado = new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Escaneado, "Ana Pérez", fecha, null, null);
        Assert.Equal("Ana Pérez", estado.EscaneadoPor);
        Assert.Equal(fecha, estado.FechaEscaneo);
        Assert.Null(estado.ConfirmadoPor);
        Assert.Null(estado.FechaConfirmacion);
    }

    /// <summary>
    /// La RowVersion nueva no debe estorbar a las pruebas en memoria que crean traslados sin
    /// llenarla (el InMemory la genera, como SQL Server).
    /// </summary>
    [Fact]
    public async Task TrasladoTramite_SeGuardaEnMemoriaSinLlenarRowVersion()
    {
        await using var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        db.TrasladosTramite.Add(new TrasladoTramite
        {
            EnvioId = 1, UsuarioId = Guid.NewGuid(), NombreUsuario = "Ana Pérez",
            FechaRecogida = DateTime.UtcNow, Activo = true
        });
        await db.SaveChangesAsync();

        var traslado = await db.TrasladosTramite.SingleAsync();
        traslado.EscaneoEntregaPorUsuarioId = Guid.NewGuid();
        traslado.NombreEscaneoEntrega = "Luis Gómez";
        traslado.FechaEscaneoEntrega = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    private static IEntityType Tipo<T>() => ModeloSqlServer().FindEntityType(typeof(T))!;

    /// <summary>Modelo con el proveedor de SQL Server, sin abrir conexión.</summary>
    private static IModel ModeloSqlServer()
    {
        using var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>()
                .UseSqlServer("Server=.;Database=SinConexion;Trusted_Connection=True;TrustServerCertificate=True")
                .Options);
        return db.Model;
    }
}
