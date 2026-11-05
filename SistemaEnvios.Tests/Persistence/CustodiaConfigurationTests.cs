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
