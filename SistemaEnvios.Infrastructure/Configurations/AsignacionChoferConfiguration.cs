using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class AsignacionChoferConfiguration : IEntityTypeConfiguration<AsignacionChofer>
{
    public void Configure(EntityTypeBuilder<AsignacionChofer> b)
    {
        b.ToTable("AsignacionesChofer", t =>
        {
            t.HasCheckConstraint("CK_AsignacionesChofer_Resultado", "Resultado BETWEEN 1 AND 6");
            t.HasCheckConstraint("CK_AsignacionesChofer_TipoConfirmacion", "TipoConfirmacion IS NULL OR TipoConfirmacion BETWEEN 1 AND 3");
        });
        b.HasKey(x => x.AsignacionChoferId);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.Resultado).HasConversion<byte>();
        b.Property(x => x.TipoConfirmacion).HasConversion<byte?>();
        b.Property(x => x.Motivo).HasMaxLength(2000);

        // Un token por entrega y un solo tramo vivo por envío: la base lo garantiza aunque el
        // código se equivoque o dos peticiones lleguen a la vez.
        b.HasIndex(x => x.TokenQr).IsUnique();
        b.HasIndex(x => x.EnvioId).IsUnique().HasFilter("[Activa] = 1");
        b.HasIndex(x => new { x.ChoferInternoId, x.Activa });
        b.HasIndex(x => x.TokenSalida).HasFilter("[TokenSalida] IS NOT NULL");

        // Solo Envio borra en cascada. Transporte también cuelga de Envio en cascada, y SQL Server
        // no admite dos caminos de cascada hacia la misma tabla.
        b.HasOne(x => x.Envio).WithMany(x => x.AsignacionesChofer).HasForeignKey(x => x.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Transporte).WithMany().HasForeignKey(x => x.TransporteId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.ChoferInterno).WithMany().HasForeignKey(x => x.ChoferInternoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.EntregadoPorChofer).WithMany().HasForeignKey(x => x.EntregadoPorChoferInternoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.EstadoOrigen).WithMany().HasForeignKey(x => x.EstadoOrigenId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Incidencia).WithMany().HasForeignKey(x => x.IncidenciaId).OnDelete(DeleteBehavior.NoAction);
    }
}
