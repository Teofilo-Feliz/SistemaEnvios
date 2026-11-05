using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class EventoCustodiaConfiguration : IEntityTypeConfiguration<EventoCustodia>
{
    public void Configure(EntityTypeBuilder<EventoCustodia> b)
    {
        b.ToTable("EventosCustodia");
        b.HasKey(x => x.EventoCustodiaId);
        b.Property(x => x.Tipo).HasMaxLength(40).IsRequired();
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.Dispositivo).HasMaxLength(300);
        b.Property(x => x.Latitud).HasPrecision(9, 6);
        b.Property(x => x.Longitud).HasPrecision(9, 6);
        b.Property(x => x.Observaciones).HasMaxLength(2000);

        b.HasIndex(x => new { x.EnvioId, x.Fecha });
        b.HasIndex(x => new { x.Tipo, x.Fecha });
        b.HasIndex(x => new { x.ChoferInternoId, x.Fecha });

        // Igual que en AsignacionesChofer: solo Envio cascadea, para no abrir dos caminos.
        b.HasOne(x => x.Envio).WithMany().HasForeignKey(x => x.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Asignacion).WithMany(x => x.Eventos).HasForeignKey(x => x.AsignacionChoferId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.ChoferInterno).WithMany().HasForeignKey(x => x.ChoferInternoId).OnDelete(DeleteBehavior.Restrict);
    }
}
