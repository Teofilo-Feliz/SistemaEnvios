using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public class HistorialEstadoEnvioConfiguration : IEntityTypeConfiguration<HistorialEstadoEnvio>
{
    public void Configure(EntityTypeBuilder<HistorialEstadoEnvio> b)
    {
        b.ToTable("HistorialesEstadoEnvio");
        b.HasKey(x => x.HistorialEstadoEnvioId);
        b.Property(x => x.Observaciones).HasMaxLength(2000);
        // El mismo largo que EstadosEnvio.Nombre, del que se copia. Sin IsRequired: en la base queda
        // NULL hasta la segunda corrida del script (después de publicar el código), y los movimientos
        // que el código viejo insertó en esa ventana no traen nombre. El interceptor lo llena siempre.
        b.Property(x => x.NombreEstado).HasMaxLength(EstadoEnvioConfiguration.LargoNombre);
        b.HasOne(x => x.Envio).WithMany(x => x.HistorialEstados).HasForeignKey(x => x.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.EstadoEnvio).WithMany().HasForeignKey(x => x.EstadoEnvioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Ubicacion).WithMany(x => x.HistorialEstados).HasForeignKey(x => x.UbicacionId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.FechaCreacion).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}
