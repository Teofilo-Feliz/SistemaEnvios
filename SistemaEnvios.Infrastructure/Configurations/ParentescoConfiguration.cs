using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class ParentescoConfiguration : IEntityTypeConfiguration<Parentesco>
{
    /// <summary>Igual que TransportePrivado.Parentesco: el texto elegido se copia al envío.</summary>
    public const int LargoNombre = 50;

    public void Configure(EntityTypeBuilder<Parentesco> b)
    {
        b.ToTable("Parentescos");
        b.HasKey(x => x.ParentescoId);
        b.Property(x => x.Nombre).HasMaxLength(LargoNombre).IsRequired();
        b.HasIndex(x => x.Nombre).IsUnique().HasDatabaseName("UX_Parentescos_Nombre");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
