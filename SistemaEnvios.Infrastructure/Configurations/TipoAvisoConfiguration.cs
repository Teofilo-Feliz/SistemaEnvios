using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class TipoAvisoConfiguration : IEntityTypeConfiguration<TipoAviso>
{
    public void Configure(EntityTypeBuilder<TipoAviso> b)
    {
        b.ToTable("TiposAviso");
        b.HasKey(x => x.Codigo);
        b.Property(x => x.Codigo).HasMaxLength(60);
        b.Property(x => x.Nombre).HasMaxLength(100).IsRequired();
        b.Property(x => x.Descripcion).HasMaxLength(300).IsRequired();
        b.HasMany(x => x.Destinos).WithOne().HasForeignKey(x => x.Codigo).OnDelete(DeleteBehavior.Cascade);
    }
}
