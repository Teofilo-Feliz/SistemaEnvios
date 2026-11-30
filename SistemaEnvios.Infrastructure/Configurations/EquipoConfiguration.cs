using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public class EquipoConfiguration : IEntityTypeConfiguration<Equipo>
{
    public void Configure(EntityTypeBuilder<Equipo> b)
    {
        b.ToTable("Equipos", t =>
            t.HasCheckConstraint("CK_Equipos_EstadoInventario", "EstadoInventario IN (1, 2)"));
        b.HasKey(x => x.EquipoId);
        b.Property(x => x.CodigoActivo).HasMaxLength(50);
        b.Property(x => x.NumeroSerie).HasMaxLength(100);
        b.Property(x => x.Marca).HasMaxLength(100).IsRequired();
        b.Property(x => x.Modelo).HasMaxLength(100).IsRequired();
        b.Property(x => x.Observaciones).HasMaxLength(2000);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => x.CodigoActivo).IsUnique().HasFilter("[CodigoActivo] IS NOT NULL");
        b.HasIndex(x => x.NumeroSerie).IsUnique().HasFilter("[NumeroSerie] IS NOT NULL");
        b.HasOne(x => x.TipoEquipo).WithMany(x => x.Equipos).HasForeignKey(x => x.TipoEquipoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.UbicacionActual).WithMany(x => x.EquiposActuales).HasForeignKey(x => x.UbicacionActualId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");

        // Asignación a filial e inventario (20261201_AsignacionEquipos.sql). Los DEFAULT de la base
        // (EstadoInventario = 1, ValidadoEnGlpi = 0) no se declaran: el código siempre manda el valor.
        b.Property(x => x.EstadoInventario).HasConversion<byte>().IsRequired();
        b.Property(x => x.GlpiItemType).HasMaxLength(50);
        b.HasOne(x => x.UbicacionAsignada).WithMany().HasForeignKey(x => x.UbicacionAsignadaId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_Equipos_UbicacionAsignada");
        b.HasIndex(x => x.UbicacionAsignadaId).HasDatabaseName("IX_Equipos_UbicacionAsignadaId");
        // Un activo de GLPI corresponde a un solo equipo, solo entre los ya vinculados.
        b.HasIndex(x => new { x.GlpiItemType, x.GlpiItemId }).IsUnique()
            .HasFilter("[GlpiItemId] IS NOT NULL").HasDatabaseName("UX_Equipos_Glpi");
    }
}
