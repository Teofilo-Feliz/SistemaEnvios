using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class DiaFeriadoConfiguration : IEntityTypeConfiguration<DiaFeriado>
{
    public void Configure(EntityTypeBuilder<DiaFeriado> b)
    {
        b.ToTable("DiasFeriados");
        b.HasKey(x => x.DiaFeriadoId);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.Fecha).HasColumnType("date");
        b.HasIndex(x => x.Fecha).IsUnique().HasDatabaseName("UX_DiasFeriados_Fecha");
        b.Property(x => x.Nombre).HasMaxLength(100).IsRequired();
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
