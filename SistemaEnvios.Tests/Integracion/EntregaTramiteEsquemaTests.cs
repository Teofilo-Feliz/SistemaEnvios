using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El token y el código de la entrega de Trámite y Archivo en Tecnología
/// (20261201_EntregaTramiteTecnologiaQr.sql). Los filtros de los índices deben decir lo mismo que
/// el script: si difieren, el modelo y la base real dejan de coincidir.
/// </summary>
public sealed class EntregaTramiteEsquemaTests
{
    [Fact]
    public void ModeloTrasladoTieneTokenYCodigo()
    {
        // Construir el modelo no abre conexión: corre sin SQL Server.
        using var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options);
        var traslado = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TrasladoTramite))!;

        var token = traslado.FindProperty(nameof(TrasladoTramite.TokenEntrega))!;
        var codigo = traslado.FindProperty(nameof(TrasladoTramite.CodigoEntrega))!;
        var fecha = traslado.FindProperty(nameof(TrasladoTramite.FechaCodigoEntrega))!;
        Assert.Equal(typeof(Guid?), token.ClrType);
        Assert.Equal(typeof(string), codigo.ClrType);
        Assert.Equal(8, codigo.GetMaxLength());
        Assert.True(codigo.IsNullable);
        Assert.Equal(typeof(DateTime?), fecha.ClrType);

        var indices = traslado.GetIndexes().ToDictionary(i => i.GetDatabaseName()!);
        var porToken = indices["IX_TrasladosTramite_TokenEntrega"];
        var porCodigo = indices["IX_TrasladosTramite_CodigoEntrega"];
        Assert.False(porToken.IsUnique);
        Assert.Equal([token], porToken.Properties);
        Assert.Equal("[TokenEntrega] IS NOT NULL", porToken.GetFilter());
        Assert.False(porCodigo.IsUnique);
        Assert.Equal([codigo], porCodigo.Properties);
        Assert.Equal("[CodigoEntrega] IS NOT NULL AND [Activo] = 1", porCodigo.GetFilter());
    }

    [Fact]
    public void ConstantesNuevas_TienenSusCodigos()
    {
        Assert.Equal("RECEPCION_TECNOLOGIA_TRAMITE", TiposEventoCustodia.RecepcionTecnologiaTramite);
        Assert.Equal("ALERTA_TECNOLOGIA_SIN_CONFIRMAR", TiposEventoCustodia.AlertaTecnologiaSinConfirmar);
        Assert.True(TiposEventoCustodia.Titulos.ContainsKey(TiposEventoCustodia.RecepcionTecnologiaTramite));
        Assert.True(TiposEventoCustodia.Titulos.ContainsKey(TiposEventoCustodia.AlertaTecnologiaSinConfirmar));
        Assert.Equal("MIN_ALERTA_CONFIRMACION_TECNOLOGIA", ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia);
        Assert.DoesNotContain(ParametrosSistemaCodigos.MinAlertaConfirmacionTecnologia, ParametrosSistemaCodigos.DeGlpi);
        Assert.Equal(1, (int)ViaRecepcionTramiteEnum.Qr);
        Assert.Equal(2, (int)ViaRecepcionTramiteEnum.Codigo);
        Assert.Equal(3, (int)ViaRecepcionTramiteEnum.SinQr);
    }
}
