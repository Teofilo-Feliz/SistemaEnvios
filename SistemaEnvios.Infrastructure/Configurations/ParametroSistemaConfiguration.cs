using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class ParametroSistemaConfiguration : IEntityTypeConfiguration<ParametroSistema>
{
    public void Configure(EntityTypeBuilder<ParametroSistema> b)
    {
        b.ToTable("ParametrosSistema", t =>
            t.HasCheckConstraint("CK_ParametrosSistema_Rango", "Minimo <= Maximo AND Valor BETWEEN Minimo AND Maximo"));
        b.HasKey(x => x.Codigo);
        b.Property(x => x.Codigo).HasMaxLength(60);
        b.Property(x => x.Unidad).HasMaxLength(20).IsRequired();
        b.Property(x => x.Descripcion).HasMaxLength(300).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public sealed class ParametroSistemaHistorialConfiguration : IEntityTypeConfiguration<ParametroSistemaHistorial>
{
    public void Configure(EntityTypeBuilder<ParametroSistemaHistorial> b)
    {
        b.ToTable("ParametrosSistemaHistorial");
        b.HasKey(x => x.ParametroSistemaHistorialId);
        b.Property(x => x.Codigo).HasMaxLength(60).IsRequired();
        b.HasIndex(x => new { x.Codigo, x.Fecha });
    }
}
