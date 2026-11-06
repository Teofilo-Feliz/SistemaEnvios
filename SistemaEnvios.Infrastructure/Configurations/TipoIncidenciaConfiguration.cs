using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class TipoIncidenciaConfiguration : IEntityTypeConfiguration<TipoIncidencia>
{
    public void Configure(EntityTypeBuilder<TipoIncidencia> b)
    {
        b.ToTable("TiposIncidencia", t =>
            t.HasCheckConstraint("CK_TiposIncidencia_Ambito", "Ambito IN (N'TRAMO', N'EQUIPO')"));
        b.HasKey(x => x.Codigo);
        b.Property(x => x.Codigo).HasMaxLength(30);
        b.Property(x => x.Nombre).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Nombre).IsUnique().HasDatabaseName("UX_TiposIncidencia_Nombre");
        b.Property(x => x.Ambito).HasMaxLength(10).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
