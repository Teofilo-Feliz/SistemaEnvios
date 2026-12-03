using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class VehiculoConfiguration : IEntityTypeConfiguration<Vehiculo>
{
    public void Configure(EntityTypeBuilder<Vehiculo> b)
    {
        b.ToTable("Vehiculos");
        b.HasKey(x => x.VehiculoId);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => x.Placa).IsUnique().HasDatabaseName("UX_Vehiculos_Placa");
        b.Property(x => x.Placa).HasMaxLength(15).IsRequired();
        b.Property(x => x.Marca).HasMaxLength(50).IsRequired();
        b.Property(x => x.Modelo).HasMaxLength(50).IsRequired();
        b.Property(x => x.Color).HasMaxLength(30).IsRequired();
        b.Property(x => x.Tipo).HasConversion<int>();
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
