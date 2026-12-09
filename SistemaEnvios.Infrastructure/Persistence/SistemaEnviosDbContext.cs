using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Persistence;

public class SistemaEnviosDbContext(DbContextOptions<SistemaEnviosDbContext> options) : DbContext(options)
{
    public DbSet<Envio> Envios => Set<Envio>();
    public DbSet<EnvioEquipo> EnvioEquipos => Set<EnvioEquipo>();
    public DbSet<Equipo> Equipos => Set<Equipo>();
    public DbSet<EstadoEnvio> EstadosEnvio => Set<EstadoEnvio>();
    public DbSet<TransicionEstadoEnvio> TransicionesEstadoEnvio => Set<TransicionEstadoEnvio>();
    public DbSet<HistorialEstadoEnvio> HistorialEstadosEnvio => Set<HistorialEstadoEnvio>();
    public DbSet<Incidencia> Incidencias => Set<Incidencia>();
    public DbSet<Recepcion> Recepciones => Set<Recepcion>();
    public DbSet<RecepcionEquipo> RecepcionEquipos => Set<RecepcionEquipo>();
    public DbSet<TipoEquipo> TiposEquipo => Set<TipoEquipo>();
    public DbSet<Transporte> Transportes => Set<Transporte>();
    public DbSet<TipoTransporte> TiposTransporte => Set<TipoTransporte>();
    public DbSet<ChoferInterno> ChoferesInternos => Set<ChoferInterno>();
    public DbSet<Vehiculo> Vehiculos => Set<Vehiculo>();
    public DbSet<PlanDiaChofer> PlanesDiaChofer => Set<PlanDiaChofer>();
    public DbSet<PlanDiaRuta> PlanesDiaRuta => Set<PlanDiaRuta>();
    public DbSet<SolicitudViajeEmergencia> SolicitudesViajeEmergencia => Set<SolicitudViajeEmergencia>();
    public DbSet<TransporteInterno> TransportesInternos => Set<TransporteInterno>();
    public DbSet<TransportePrivado> TransportesPrivados => Set<TransportePrivado>();
    public DbSet<Ubicacion> Ubicaciones => Set<Ubicacion>();
    public DbSet<ReservaEquipoEnvio> ReservasEquipoEnvio => Set<ReservaEquipoEnvio>();
    public DbSet<UsuarioReferencia> UsuariosReferencia => Set<UsuarioReferencia>();
    public DbSet<Notificacion> Notificaciones => Set<Notificacion>();
    public DbSet<NotificacionLeida> NotificacionesLeidas => Set<NotificacionLeida>();
    public DbSet<PermisoPosicion> PermisosPorPosicion => Set<PermisoPosicion>();
    public DbSet<PerfilPosicion> PerfilesPorPosicion => Set<PerfilPosicion>();
    public DbSet<AsignacionChofer> AsignacionesChofer => Set<AsignacionChofer>();
    public DbSet<EventoCustodia> EventosCustodia => Set<EventoCustodia>();
    public DbSet<TrasladoTramite> TrasladosTramite => Set<TrasladoTramite>();
    public DbSet<ParametroSistema> ParametrosSistema => Set<ParametroSistema>();
    public DbSet<ParametroSistemaHistorial> ParametrosSistemaHistorial => Set<ParametroSistemaHistorial>();
    public DbSet<TipoIncidencia> TiposIncidencia => Set<TipoIncidencia>();
    public DbSet<CambioConfiguracion> CambiosConfiguracion => Set<CambioConfiguracion>();
    public DbSet<DiaFeriado> DiasFeriados => Set<DiaFeriado>();
    public DbSet<Parentesco> Parentescos => Set<Parentesco>();
    public DbSet<TipoAviso> TiposAviso => Set<TipoAviso>();
    public DbSet<TipoAvisoDestino> TiposAvisoDestino => Set<TipoAvisoDestino>();
    public DbSet<AsignacionEquipo> AsignacionesEquipo => Set<AsignacionEquipo>();
    public DbSet<PendienteSincronizacionGlpi> PendientesSincronizacionGlpi => Set<PendienteSincronizacionGlpi>();

    /// <summary>
    /// Todo se guarda en UTC, pero SQL Server devuelve las fechas sin zona horaria. Sin esto el
    /// JSON sale sin la "Z" y el navegador interpreta la hora como local: un movimiento de las
    /// 18:01 aparece a las 22:01. Se marca al leer, en un solo sitio, en vez de recordarlo en
    /// cada consulta.
    /// </summary>
    private static readonly ValueConverter<DateTime, DateTime> ALecturaUtc = new(
        aLaBase => aLaBase,
        deLaBase => DateTime.SpecifyKind(deLaBase, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> ALecturaUtcOpcional = new(
        aLaBase => aLaBase,
        deLaBase => deLaBase.HasValue ? DateTime.SpecifyKind(deLaBase.Value, DateTimeKind.Utc) : deLaBase);

    /// <summary>
    /// ENV-AAAA-MM-######. Tiene que decir lo mismo que Database/SistemaEnviosDB.sql; si se
    /// separan, ElModeloCoincideConElEsquemaReal falla contra la base real.
    /// </summary>
    internal const string ExpresionNumeroEnvio =
        "'ENV-' + LEFT(CONVERT(VARCHAR(10), DATEADD(HOUR, -4, FechaCreacion), 126), 7)"
        + " + '-' + RIGHT('000000' + CAST(EnvioId AS VARCHAR(10)), 6)";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SistemaEnviosDbContext).Assembly);

        // NumeroEnvio lo calcula SQL Server a partir de FechaCreacion y EnvioId. Se declara solo
        // para ese proveedor porque el InMemory de las pruebas no sabe calcular nada: dejaría a
        // todos los envíos sin número y además ignoraría el que siembra cada prueba.
        //
        // Esa diferencia obliga a que el formato se compruebe contra el motor real, no en
        // memoria. Lo hace NumeroEnvioSqlServerTests, incluidas las fronteras de mes.
        if (Database.IsSqlServer())
        {
            modelBuilder.Entity<Envio>()
                .Property(x => x.NumeroEnvio)
                .HasComputedColumnSql(ExpresionNumeroEnvio, stored: true);
        }

        foreach (var entidad in modelBuilder.Model.GetEntityTypes())
            foreach (var propiedad in entidad.GetProperties())
            {
                if (propiedad.ClrType == typeof(DateTime)) propiedad.SetValueConverter(ALecturaUtc);
                else if (propiedad.ClrType == typeof(DateTime?)) propiedad.SetValueConverter(ALecturaUtcOpcional);
            }

        base.OnModelCreating(modelBuilder);
    }
}
