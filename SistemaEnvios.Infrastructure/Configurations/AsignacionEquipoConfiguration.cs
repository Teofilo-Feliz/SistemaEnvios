using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

/// <summary>Igual que dbo.AsignacionesEquipo en 20261201_AsignacionEquipos.sql.</summary>
public sealed class AsignacionEquipoConfiguration : IEntityTypeConfiguration<AsignacionEquipo>
{
    public void Configure(EntityTypeBuilder<AsignacionEquipo> b)
    {
        b.ToTable("AsignacionesEquipo", t =>
            t.HasCheckConstraint("CK_AsignacionesEquipo_Accion", "Accion IN (1, 2, 3, 4, 5)"));
        b.HasKey(x => x.AsignacionEquipoId).HasName("PK_AsignacionesEquipo");
        b.Property(x => x.Accion).HasConversion<byte>().IsRequired();
        b.Property(x => x.Motivo).HasMaxLength(500);

        // La ficha del equipo lee su historial en orden.
        b.HasIndex(x => new { x.EquipoId, x.Fecha }).HasDatabaseName("IX_AsignacionesEquipo_Equipo_Fecha");
        b.HasIndex(x => x.EnvioId).HasDatabaseName("IX_AsignacionesEquipo_EnvioId").HasFilter("[EnvioId] IS NOT NULL");

        // Sin cascadas: el historial de un equipo no debe desaparecer con nada.
        b.HasOne(x => x.Equipo).WithMany().HasForeignKey(x => x.EquipoId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_AsignacionesEquipo_Equipos");
        b.HasOne(x => x.UbicacionAnterior).WithMany().HasForeignKey(x => x.UbicacionAnteriorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_AsignacionesEquipo_UbicacionAnterior");
        b.HasOne(x => x.UbicacionNueva).WithMany().HasForeignKey(x => x.UbicacionNuevaId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_AsignacionesEquipo_UbicacionNueva");
        b.HasOne(x => x.Envio).WithMany().HasForeignKey(x => x.EnvioId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_AsignacionesEquipo_Envios");
    }
}
