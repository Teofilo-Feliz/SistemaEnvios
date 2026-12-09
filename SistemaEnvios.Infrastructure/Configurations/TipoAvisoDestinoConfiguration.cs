using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class TipoAvisoDestinoConfiguration : IEntityTypeConfiguration<TipoAvisoDestino>
{
    public void Configure(EntityTypeBuilder<TipoAvisoDestino> b)
    {
        b.ToTable("TiposAvisoDestino");
        b.HasKey(x => new { x.Codigo, x.Rol });
        b.Property(x => x.Codigo).HasMaxLength(60);
        // Igual que Notificaciones.DestinatarioRol.
        b.Property(x => x.Rol).HasMaxLength(50);
    }
}
