using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class PlanDiaRutaConfiguration : IEntityTypeConfiguration<PlanDiaRuta>
{
    public void Configure(EntityTypeBuilder<PlanDiaRuta> b)
    {
        b.ToTable("PlanesDiaRuta");
        b.HasKey(x => new { x.PlanDiaChoferId, x.UbicacionId });
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
        b.HasIndex(x => x.UbicacionId).HasDatabaseName("IX_PlanesDiaRuta_Ubicacion");

        b.HasOne(x => x.Plan).WithMany(x => x.Ruta).HasForeignKey(x => x.PlanDiaChoferId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Ubicacion).WithMany().HasForeignKey(x => x.UbicacionId).OnDelete(DeleteBehavior.Restrict);
    }
}
