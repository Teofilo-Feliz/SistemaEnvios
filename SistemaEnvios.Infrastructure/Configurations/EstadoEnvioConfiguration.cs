using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public class EstadoEnvioConfiguration : IEntityTypeConfiguration<EstadoEnvio>
{
    /// <summary>También el de HistorialesEstadoEnvio.NombreEstado, que lo copia.</summary>
    public const int LargoNombre = 100;
    public const int LargoDescripcion = 500;

    public void Configure(EntityTypeBuilder<EstadoEnvio> b)
    {
        b.ToTable("EstadosEnvio");
        b.HasKey(x => x.EstadoEnvioId);
        b.Property(x => x.Codigo).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Codigo).IsUnique();
        b.Property(x => x.Nombre).HasMaxLength(LargoNombre).IsRequired();
        b.Property(x => x.Descripcion).HasMaxLength(LargoDescripcion);
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
