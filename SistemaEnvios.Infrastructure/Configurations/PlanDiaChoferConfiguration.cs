using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class PlanDiaChoferConfiguration : IEntityTypeConfiguration<PlanDiaChofer>
{
    public void Configure(EntityTypeBuilder<PlanDiaChofer> b)
    {
        b.ToTable("PlanesDiaChofer");
        b.HasKey(x => x.PlanDiaChoferId);
        b.Property(x => x.Fecha).HasColumnType("date");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");

        b.HasIndex(x => new { x.Fecha, x.ChoferInternoId }).IsUnique().HasDatabaseName("UX_PlanesDiaChofer_Fecha_Chofer");
        // Un vehículo con un solo chofer no terminado por día. InMemory no aplica filtros: el
        // servicio lo comprueba antes; este índice es el resguardo ante dos pantallas a la vez.
        b.HasIndex(x => new { x.Fecha, x.VehiculoId }).IsUnique()
            .HasFilter("[TerminoRuta] = 0 AND [VehiculoId] IS NOT NULL")
            .HasDatabaseName("UX_PlanesDiaChofer_VehiculoActivo");
        b.HasIndex(x => new { x.ChoferInternoId, x.Fecha }).HasDatabaseName("IX_PlanesDiaChofer_ChoferFecha");

        b.HasOne(x => x.ChoferInterno).WithMany().HasForeignKey(x => x.ChoferInternoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Vehiculo).WithMany().HasForeignKey(x => x.VehiculoId).OnDelete(DeleteBehavior.Restrict);
    }
}
