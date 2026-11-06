using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class CambioConfiguracionConfiguration : IEntityTypeConfiguration<CambioConfiguracion>
{
    public void Configure(EntityTypeBuilder<CambioConfiguracion> b)
    {
        b.ToTable("CambiosConfiguracion");
        b.HasKey(x => x.CambioConfiguracionId);
        b.Property(x => x.Seccion).HasMaxLength(40).IsRequired();
        b.Property(x => x.Elemento).HasMaxLength(200).IsRequired();
        b.Property(x => x.ValorAnterior).HasMaxLength(300);
        b.Property(x => x.ValorNuevo).HasMaxLength(300);
        b.HasIndex(x => new { x.Seccion, x.Fecha });
    }
}
