using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Persistence;

/// <summary>
/// El mapeo EF de la asignación de equipos a filiales tiene que decir lo mismo que
/// Database/Migrations/20261201_AsignacionEquipos.sql: columnas de Equipos, historial
/// AsignacionesEquipo y cola PendientesSincronizacionGlpi, con los mismos nombres de índice y llave.
/// </summary>
public sealed class InventarioConfigurationTests
{
    [Fact]
    public void Enums_TienenLosValoresFijados()
    {
        Assert.Equal(1, (byte)EstadoInventarioEquipoEnum.Activo);
        Assert.Equal(2, (byte)EstadoInventarioEquipoEnum.DadoDeBaja);

        Assert.Equal(1, (byte)AccionInventarioEnum.CargaInicial);
        Assert.Equal(2, (byte)AccionInventarioEnum.Alta);
        Assert.Equal(3, (byte)AccionInventarioEnum.Asignacion);
        Assert.Equal(4, (byte)AccionInventarioEnum.QuitarDeFilial);
        Assert.Equal(5, (byte)AccionInventarioEnum.Baja);

        Assert.Equal(1, (byte)EstadoSincronizacionGlpiEnum.Pendiente);
        Assert.Equal(2, (byte)EstadoSincronizacionGlpiEnum.Enviado);
        Assert.Equal(3, (byte)EstadoSincronizacionGlpiEnum.Error);
    }

    [Fact]
    public void Equipo_NaceActivoYSinValidarEnGlpi()
    {
        var equipo = new Equipo();
        Assert.Equal(EstadoInventarioEquipoEnum.Activo, equipo.EstadoInventario);
        Assert.False(equipo.ValidadoEnGlpi);
        Assert.Null(equipo.UbicacionAsignadaId);
    }

    [Fact]
    public void Equipo_ColumnasNuevas_Mapeadas()
    {
        var equipo = Tipo<Equipo>();
        var tabla = StoreObjectIdentifier.Table("Equipos", null);

        AssertColumna(equipo, tabla, nameof(Equipo.UbicacionAsignadaId), typeof(int?), nullable: true);
        AssertColumna(equipo, tabla, nameof(Equipo.FechaBaja), typeof(DateTime?), nullable: true);
        AssertColumna(equipo, tabla, nameof(Equipo.UsuarioBajaId), typeof(Guid?), nullable: true);
        AssertColumna(equipo, tabla, nameof(Equipo.GlpiItemId), typeof(int?), nullable: true);
        AssertColumna(equipo, tabla, nameof(Equipo.GlpiItemType), typeof(string), nullable: true);
        AssertColumna(equipo, tabla, nameof(Equipo.ValidadoEnGlpi), typeof(bool), nullable: false);
        AssertColumna(equipo, tabla, nameof(Equipo.FechaValidacionGlpi), typeof(DateTime?), nullable: true);
        Assert.Equal(50, equipo.FindProperty(nameof(Equipo.GlpiItemType))!.GetMaxLength());

        var estado = AssertColumna(equipo, tabla, nameof(Equipo.EstadoInventario), typeof(EstadoInventarioEquipoEnum), nullable: false);
        Assert.Equal(typeof(byte), estado.GetProviderClrType());
        Assert.Equal("tinyint", estado.GetColumnType());

        Assert.Contains(equipo.GetCheckConstraints(), c => c.Name == "CK_Equipos_EstadoInventario");
    }

    [Fact]
    public void Equipo_IndicesYLlaveDeFilialAsignada()
    {
        var equipo = Tipo<Equipo>();

        var porFilial = Assert.Single(equipo.GetIndexes(), i => i.GetDatabaseName() == "IX_Equipos_UbicacionAsignadaId");
        Assert.False(porFilial.IsUnique);
        Assert.Equal(nameof(Equipo.UbicacionAsignadaId), porFilial.Properties.Single().Name);

        var glpi = Assert.Single(equipo.GetIndexes(), i => i.GetDatabaseName() == "UX_Equipos_Glpi");
        Assert.True(glpi.IsUnique);
        Assert.Equal([nameof(Equipo.GlpiItemType), nameof(Equipo.GlpiItemId)], glpi.Properties.Select(p => p.Name));
        Assert.Equal("[GlpiItemId] IS NOT NULL", glpi.GetFilter());

        var fk = Assert.Single(equipo.GetForeignKeys(), f => f.Properties.Single().Name == nameof(Equipo.UbicacionAsignadaId));
        Assert.Equal(typeof(Ubicacion), fk.PrincipalEntityType.ClrType);
        Assert.False(fk.IsRequired);
        Assert.Equal("FK_Equipos_UbicacionAsignada", fk.GetConstraintName());
        Assert.NotEqual(DeleteBehavior.Cascade, fk.DeleteBehavior);
        Assert.Equal(nameof(Equipo.UbicacionAsignada), fk.DependentToPrincipal!.Name);
    }

    [Fact]
    public void AsignacionEquipo_Mapeo()
    {
        var asignacion = Tipo<AsignacionEquipo>();
        var tabla = StoreObjectIdentifier.Table("AsignacionesEquipo", null);
        Assert.Equal("AsignacionesEquipo", asignacion.GetTableName());
        Assert.Equal(nameof(AsignacionEquipo.AsignacionEquipoId), asignacion.FindPrimaryKey()!.Properties.Single().Name);
        Assert.Equal("PK_AsignacionesEquipo", asignacion.FindPrimaryKey()!.GetName());

        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.EquipoId), typeof(int), nullable: false);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.UbicacionAnteriorId), typeof(int?), nullable: true);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.UbicacionNuevaId), typeof(int?), nullable: true);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.Motivo), typeof(string), nullable: true);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.EnvioId), typeof(int?), nullable: true);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.UsuarioId), typeof(Guid), nullable: false);
        AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.Fecha), typeof(DateTime), nullable: false);
        Assert.Equal(500, asignacion.FindProperty(nameof(AsignacionEquipo.Motivo))!.GetMaxLength());

        var accion = AssertColumna(asignacion, tabla, nameof(AsignacionEquipo.Accion), typeof(AccionInventarioEnum), nullable: false);
        Assert.Equal(typeof(byte), accion.GetProviderClrType());
        Assert.Contains(asignacion.GetCheckConstraints(), c => c.Name == "CK_AsignacionesEquipo_Accion");

        var porEquipo = Assert.Single(asignacion.GetIndexes(), i => i.GetDatabaseName() == "IX_AsignacionesEquipo_Equipo_Fecha");
        Assert.Equal([nameof(AsignacionEquipo.EquipoId), nameof(AsignacionEquipo.Fecha)], porEquipo.Properties.Select(p => p.Name));
        var porEnvio = Assert.Single(asignacion.GetIndexes(), i => i.GetDatabaseName() == "IX_AsignacionesEquipo_EnvioId");
        Assert.Equal("[EnvioId] IS NOT NULL", porEnvio.GetFilter());

        // Sin cascadas: el historial de un equipo no desaparece con nada.
        AssertFk(asignacion, nameof(AsignacionEquipo.EquipoId), typeof(Equipo), "FK_AsignacionesEquipo_Equipos", nameof(AsignacionEquipo.Equipo));
        AssertFk(asignacion, nameof(AsignacionEquipo.UbicacionAnteriorId), typeof(Ubicacion), "FK_AsignacionesEquipo_UbicacionAnterior", nameof(AsignacionEquipo.UbicacionAnterior));
        AssertFk(asignacion, nameof(AsignacionEquipo.UbicacionNuevaId), typeof(Ubicacion), "FK_AsignacionesEquipo_UbicacionNueva", nameof(AsignacionEquipo.UbicacionNueva));
        AssertFk(asignacion, nameof(AsignacionEquipo.EnvioId), typeof(Envio), "FK_AsignacionesEquipo_Envios", nameof(AsignacionEquipo.Envio));
    }

    [Fact]
    public void PendienteSincronizacionGlpi_Mapeo()
    {
        var pendiente = Tipo<PendienteSincronizacionGlpi>();
        var tabla = StoreObjectIdentifier.Table("PendientesSincronizacionGlpi", null);
        Assert.Equal("PendientesSincronizacionGlpi", pendiente.GetTableName());
        Assert.Equal("PK_PendientesSincronizacionGlpi", pendiente.FindPrimaryKey()!.GetName());

        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.PendienteSincronizacionGlpiId), typeof(long), nullable: false);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.EquipoId), typeof(int), nullable: false);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.Datos), typeof(string), nullable: false);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.Intentos), typeof(int), nullable: false);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.UltimoError), typeof(string), nullable: true);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.FechaCreacion), typeof(DateTime), nullable: false);
        AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.FechaProceso), typeof(DateTime?), nullable: true);
        Assert.Null(pendiente.FindProperty(nameof(PendienteSincronizacionGlpi.Datos))!.GetMaxLength());
        Assert.Equal(1000, pendiente.FindProperty(nameof(PendienteSincronizacionGlpi.UltimoError))!.GetMaxLength());

        var operacion = AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.Operacion), typeof(AccionInventarioEnum), nullable: false);
        Assert.Equal(typeof(byte), operacion.GetProviderClrType());
        var estado = AssertColumna(pendiente, tabla, nameof(PendienteSincronizacionGlpi.Estado), typeof(EstadoSincronizacionGlpiEnum), nullable: false);
        Assert.Equal(typeof(byte), estado.GetProviderClrType());
        Assert.Contains(pendiente.GetCheckConstraints(), c => c.Name == "CK_PendientesSincronizacionGlpi_Operacion");
        Assert.Contains(pendiente.GetCheckConstraints(), c => c.Name == "CK_PendientesSincronizacionGlpi_Estado");

        var porEstado = Assert.Single(pendiente.GetIndexes(), i => i.GetDatabaseName() == "IX_PendientesSincronizacionGlpi_Estado_Fecha");
        Assert.Equal([nameof(PendienteSincronizacionGlpi.Estado), nameof(PendienteSincronizacionGlpi.FechaCreacion)], porEstado.Properties.Select(p => p.Name));
        Assert.Single(pendiente.GetIndexes(), i => i.GetDatabaseName() == "IX_PendientesSincronizacionGlpi_EquipoId");

        AssertFk(pendiente, nameof(PendienteSincronizacionGlpi.EquipoId), typeof(Equipo), "FK_PendientesSincronizacionGlpi_Equipos", nameof(PendienteSincronizacionGlpi.Equipo));
    }

    [Fact]
    public async Task Historial_SeGuardaYSeLeeConSusRelaciones()
    {
        await using var db = CrearContexto();
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var filial = new Ubicacion { Nombre = "Santiago", CodigoCentro = "SANTIAGO", Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        var equipo = new Equipo { Marca = "Dell", Modelo = "Latitude", TipoEquipo = tipo, UbicacionActual = tecnologia, UbicacionAsignada = filial };
        var estado = new EstadoEnvio { Codigo = "CREADO", Nombre = "Creado", Activo = true };
        var envio = new Envio
        {
            UbicacionOrigen = tecnologia, UbicacionDestino = filial, EstadoEnvio = estado,
            Direccion = DireccionEnvioEnum.HaciaFilial, NumeroEnvio = "ENV-2026-12-000001"
        };
        db.AddRange(tecnologia, filial, tipo, equipo, estado);

        // La navegación Envio se asigna antes de guardar (el envío aún no tiene id).
        db.AsignacionesEquipo.Add(new AsignacionEquipo
        {
            Equipo = equipo, UbicacionNueva = filial, Accion = AccionInventarioEnum.Asignacion,
            Envio = envio, UsuarioId = Guid.NewGuid(), Fecha = DateTime.UtcNow
        });
        db.PendientesSincronizacionGlpi.Add(new PendienteSincronizacionGlpi
        {
            Equipo = equipo, Operacion = AccionInventarioEnum.Asignacion, Datos = "{}",
            Estado = EstadoSincronizacionGlpiEnum.Pendiente, FechaCreacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var leida = await db.AsignacionesEquipo
            .Include(x => x.Equipo).ThenInclude(x => x.UbicacionAsignada)
            .Include(x => x.UbicacionNueva).Include(x => x.UbicacionAnterior).Include(x => x.Envio)
            .SingleAsync();
        Assert.Equal("Santiago", leida.UbicacionNueva!.Nombre);
        Assert.Null(leida.UbicacionAnterior);
        Assert.Equal("ENV-2026-12-000001", leida.Envio!.NumeroEnvio);
        Assert.Equal("Santiago", leida.Equipo.UbicacionAsignada!.Nombre);
        Assert.Equal(EstadoInventarioEquipoEnum.Activo, leida.Equipo.EstadoInventario);

        var cola = await db.PendientesSincronizacionGlpi.SingleAsync();
        Assert.Equal(0, cola.Intentos);
        Assert.Equal(EstadoSincronizacionGlpiEnum.Pendiente, cola.Estado);
    }

    private static IProperty AssertColumna(IEntityType tipo, StoreObjectIdentifier tabla, string propiedad, Type clr, bool nullable)
    {
        var p = tipo.FindProperty(propiedad);
        Assert.NotNull(p);
        Assert.Equal(propiedad, p.GetColumnName(tabla));
        Assert.Equal(clr, p.ClrType);
        Assert.Equal(nullable, p.IsColumnNullable(tabla));
        return p;
    }

    private static void AssertFk(IEntityType tipo, string propiedad, Type principal, string nombre, string navegacion)
    {
        var fk = Assert.Single(tipo.GetForeignKeys(), f => f.Properties.Single().Name == propiedad);
        Assert.Equal(principal, fk.PrincipalEntityType.ClrType);
        Assert.Equal(nombre, fk.GetConstraintName());
        Assert.NotEqual(DeleteBehavior.Cascade, fk.DeleteBehavior);
        Assert.Equal(navegacion, fk.DependentToPrincipal!.Name);
    }

    private static IEntityType Tipo<T>() => ModeloSqlServer().FindEntityType(typeof(T))!;

    /// <summary>
    /// Modelo con el proveedor de SQL Server, sin abrir conexión (ver CustodiaConfigurationTests).
    /// El de diseño, porque el modelo de ejecución no guarda las restricciones CHECK.
    /// </summary>
    private static IModel ModeloSqlServer()
    {
        using var db = new SistemaEnviosDbContext(
            new DbContextOptionsBuilder<SistemaEnviosDbContext>()
                .UseSqlServer("Server=.;Database=SinConexion;Trusted_Connection=True;TrustServerCertificate=True")
                .Options);
        return db.GetService<IDesignTimeModel>().Model;
    }

    private static SistemaEnviosDbContext CrearContexto() =>
        new(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
}
