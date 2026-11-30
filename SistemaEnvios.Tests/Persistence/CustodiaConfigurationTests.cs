using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Persistence;

/// <summary>
/// Las reglas de custodia que la base debe hacer cumplir aunque el código falle: un solo tramo
/// activo por envío, un token de QR que no se repite, y un usuario vinculado a un solo chofer.
/// </summary>
public sealed class CustodiaConfigurationTests
{
    [Fact]
    public void Asignacion_TokenQrEsUnico() =>
        Assert.Contains(Tipo<AsignacionChofer>().GetIndexes(),
            i => i.IsUnique && i.Properties.Single().Name == nameof(AsignacionChofer.TokenQr));

    [Fact]
    public void Asignacion_UnaSolaActivaPorEnvio() =>
        Assert.Contains(Tipo<AsignacionChofer>().GetIndexes(),
            i => i.IsUnique
                 && i.Properties.Single().Name == nameof(AsignacionChofer.EnvioId)
                 && i.GetFilter() == "[Activa] = 1");

    [Fact]
    public void ChoferInterno_UsuarioUnicoCuandoExiste() =>
        Assert.Contains(Tipo<ChoferInterno>().GetIndexes(),
            i => i.IsUnique
                 && i.Properties.Single().Name == nameof(ChoferInterno.UsuarioId)
                 && i.GetFilter() == "[UsuarioId] IS NOT NULL");

    /// <summary>
    /// Igual que 20261127_TramiteArchivo.sql: un solo traslado vivo por envío (índice filtrado) y
    /// los traslados activos de un usuario, con los mismos nombres de índice que el script.
    /// </summary>
    [Fact]
    public void TrasladoTramite_Mapeo()
    {
        var traslado = Tipo<TrasladoTramite>();
        Assert.Equal("TrasladosTramite", traslado.GetTableName());

        var unico = Assert.Single(traslado.GetIndexes(), i => i.GetDatabaseName() == "UX_TrasladosTramite_EnvioActivo");
        Assert.True(unico.IsUnique);
        Assert.Equal(nameof(TrasladoTramite.EnvioId), unico.Properties.Single().Name);
        Assert.Equal("[Activo] = 1", unico.GetFilter());

        var porUsuario = Assert.Single(traslado.GetIndexes(), i => i.GetDatabaseName() == "IX_TrasladosTramite_Usuario_Activo");
        Assert.False(porUsuario.IsUnique);
        Assert.Equal([nameof(TrasladoTramite.UsuarioId), nameof(TrasladoTramite.Activo)], porUsuario.Properties.Select(p => p.Name));

        Assert.Equal(200, traslado.FindProperty(nameof(TrasladoTramite.NombreUsuario))!.GetMaxLength());
        Assert.False(traslado.FindProperty(nameof(TrasladoTramite.NombreUsuario))!.IsNullable);
        Assert.Equal(500, traslado.FindProperty(nameof(TrasladoTramite.MotivoEntregaEnNombre))!.GetMaxLength());
        Assert.True(traslado.FindProperty(nameof(TrasladoTramite.MotivoEntregaEnNombre))!.IsNullable);
        Assert.True(traslado.FindProperty(nameof(TrasladoTramite.FechaEntrega))!.IsNullable);
        Assert.True(traslado.FindProperty(nameof(TrasladoTramite.EntregadoPorUsuarioId))!.IsNullable);

        var fk = Assert.Single(traslado.GetForeignKeys());
        Assert.Equal(typeof(Envio), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);
    }

    /// <summary>
    /// Igual que 20261130_ConfirmacionEntregaSede.sql: el token del QR del chofer en la sede y su
    /// código corto (y desde cuándo valen), con los mismos nombres de índice que el script. El código solo se busca
    /// mientras la asignación sigue activa.
    /// </summary>
    [Fact]
    public void AsignacionChofer_TokenYCodigoEntregaSede_Mapeados()
    {
        var asignacion = Tipo<AsignacionChofer>();

        var token = asignacion.FindProperty(nameof(AsignacionChofer.TokenEntregaSede))!;
        Assert.Equal(typeof(Guid?), token.ClrType);
        Assert.True(token.IsNullable);
        var codigo = asignacion.FindProperty(nameof(AsignacionChofer.CodigoEntregaSede))!;
        Assert.Equal(typeof(string), codigo.ClrType);
        Assert.True(codigo.IsNullable);
        Assert.Equal(8, codigo.GetMaxLength());
        // Desde cuándo vale el QR/código: al renovarlo cambia solo esta fecha, no FechaEntregaDestino.
        var desde = asignacion.FindProperty(nameof(AsignacionChofer.FechaCodigoEntregaSede));
        Assert.NotNull(desde);
        Assert.Equal(typeof(DateTime?), desde.ClrType);
        Assert.True(desde.IsNullable);

        var porToken = Assert.Single(asignacion.GetIndexes(), i => i.GetDatabaseName() == "IX_AsignacionesChofer_TokenEntregaSede");
        Assert.False(porToken.IsUnique);
        Assert.Equal(nameof(AsignacionChofer.TokenEntregaSede), porToken.Properties.Single().Name);
        Assert.Equal("[TokenEntregaSede] IS NOT NULL", porToken.GetFilter());

        var porCodigo = Assert.Single(asignacion.GetIndexes(), i => i.GetDatabaseName() == "IX_AsignacionesChofer_CodigoEntregaSede");
        Assert.False(porCodigo.IsUnique);
        Assert.Equal(nameof(AsignacionChofer.CodigoEntregaSede), porCodigo.Properties.Single().Name);
        Assert.Equal("[CodigoEntregaSede] IS NOT NULL AND [Activa] = 1", porCodigo.GetFilter());
    }

    [Theory]
    [InlineData(typeof(AsignacionChofer), "AsignacionesChofer")]
    [InlineData(typeof(EventoCustodia), "EventosCustodia")]
    [InlineData(typeof(ParametroSistema), "ParametrosSistema")]
    [InlineData(typeof(ParametroSistemaHistorial), "ParametrosSistemaHistorial")]
    public void TablasNuevas_TienenSuNombre(Type entidad, string tabla) =>
        Assert.Equal(tabla, ModeloSqlServer().FindEntityType(entidad)!.GetTableName());

    [Fact]
    public void Coordenadas_TienenSeisDecimales()
    {
        var evento = Tipo<EventoCustodia>();
        Assert.Equal(9, evento.FindProperty(nameof(EventoCustodia.Latitud))!.GetPrecision());
        Assert.Equal(6, evento.FindProperty(nameof(EventoCustodia.Longitud))!.GetScale());
    }

    [Fact]
    public async Task Asignacion_SeGuardaYSeLeeConSusRelaciones()
    {
        await using var db = CrearContexto();
        var estado = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        var ubicacion = new Ubicacion { Nombre = "Santiago", CodigoCentro = "SANTIAGO", Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var chofer = new ChoferInterno { NombreCompleto = "Ramón Castillo", NumeroEmpleado = "EMP-1", Activo = true, UsuarioId = Guid.NewGuid() };
        var tipo = new TipoTransporte { Codigo = "INTERNO", Nombre = "Interno", Estrategia = EstrategiaTransporteEnum.TransportacionInstitucional, Activo = true };
        var envio = new Envio
        {
            UbicacionOrigen = ubicacion, UbicacionDestino = ubicacion, EstadoEnvio = estado,
            Direccion = DireccionEnvioEnum.HaciaTecnologia, NumeroEnvio = "ENV-2026-11-000001"
        };
        var transporte = new Transporte { Envio = envio, TipoTransporte = tipo };
        db.AddRange(estado, ubicacion, chofer, tipo, envio, transporte);
        await db.SaveChangesAsync();

        var asignacion = new AsignacionChofer
        {
            EnvioId = envio.EnvioId, TransporteId = transporte.TransporteId, ChoferInternoId = chofer.ChoferInternoId,
            EstadoOrigenId = estado.EstadoEnvioId, EntregadoPorUsuarioId = Guid.NewGuid(), TokenQr = Guid.NewGuid(),
            FechaEntrega = DateTime.UtcNow, Resultado = ResultadoAsignacionChoferEnum.Pendiente, Activa = true
        };
        db.AsignacionesChofer.Add(asignacion);
        db.EventosCustodia.Add(new EventoCustodia
        {
            EnvioId = envio.EnvioId, Asignacion = asignacion, Tipo = TiposEventoCustodia.EntregaAChofer,
            ChoferInternoId = chofer.ChoferInternoId, Fecha = DateTime.UtcNow, Latitud = 19.451234m, Longitud = -70.697654m
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var leida = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno).Include(x => x.EstadoOrigen).Include(x => x.Eventos)
            .SingleAsync();

        Assert.Equal("Ramón Castillo", leida.ChoferInterno.NombreCompleto);
        Assert.Equal(EstadoEnvioCodigos.EnFilial, leida.EstadoOrigen.Codigo);
        Assert.Equal(TiposEventoCustodia.EntregaAChofer, Assert.Single(leida.Eventos).Tipo);
        Assert.Single(await db.Envios.Where(x => x.AsignacionesChofer.Any()).ToListAsync());
    }

    private static IEntityType Tipo<T>() => ModeloSqlServer().FindEntityType(typeof(T))!;

    /// <summary>
    /// Modelo con el proveedor de SQL Server, sin abrir conexión: los filtros de índice y los
    /// nombres de tabla son metadatos de ese proveedor y el InMemory no los conserva.
    /// </summary>
    private static IModel ModeloSqlServer()
    {
        using var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>()
                .UseSqlServer("Server=.;Database=SinConexion;Trusted_Connection=True;TrustServerCertificate=True")
                .Options);
        return db.Model;
    }

    private static SistemaEnviosDbContext CrearContexto() =>
        new(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
}
