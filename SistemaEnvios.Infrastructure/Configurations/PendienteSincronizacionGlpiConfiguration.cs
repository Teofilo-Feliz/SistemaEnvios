using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

/// <summary>Igual que dbo.PendientesSincronizacionGlpi en 20261201_AsignacionEquipos.sql.</summary>
public sealed class PendienteSincronizacionGlpiConfiguration : IEntityTypeConfiguration<PendienteSincronizacionGlpi>
{
    public void Configure(EntityTypeBuilder<PendienteSincronizacionGlpi> b)
    {
        b.ToTable("PendientesSincronizacionGlpi", t =>
        {
            t.HasCheckConstraint("CK_PendientesSincronizacionGlpi_Operacion", "Operacion IN (2, 3, 4, 5)");
            t.HasCheckConstraint("CK_PendientesSincronizacionGlpi_Estado", "Estado IN (1, 2, 3)");
        });
        b.HasKey(x => x.PendienteSincronizacionGlpiId).HasName("PK_PendientesSincronizacionGlpi");
        b.Property(x => x.Operacion).HasConversion<byte>().IsRequired();
        b.Property(x => x.Estado).HasConversion<byte>().IsRequired();
        // NVARCHAR(MAX): sin longitud.
        b.Property(x => x.Datos).IsRequired();
        b.Property(x => x.UltimoError).HasMaxLength(1000);
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");

        // El futuro procesador toma los pendientes en orden de llegada.
        b.HasIndex(x => new { x.Estado, x.FechaCreacion }).HasDatabaseName("IX_PendientesSincronizacionGlpi_Estado_Fecha");
        b.HasIndex(x => x.EquipoId).HasDatabaseName("IX_PendientesSincronizacionGlpi_EquipoId");

        b.HasOne(x => x.Equipo).WithMany().HasForeignKey(x => x.EquipoId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_PendientesSincronizacionGlpi_Equipos");
    }
}
