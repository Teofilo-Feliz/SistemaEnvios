using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class SolicitudViajeEmergenciaConfiguration : IEntityTypeConfiguration<SolicitudViajeEmergencia>
{
    public void Configure(EntityTypeBuilder<SolicitudViajeEmergencia> b)
    {
        b.ToTable("SolicitudesViajeEmergencia");
        b.HasKey(x => x.SolicitudViajeEmergenciaId);
        b.Property(x => x.Fecha).HasColumnType("date");
        b.Property(x => x.Motivo).HasMaxLength(200).IsRequired();
        b.Property(x => x.FechaSolicitud).HasDefaultValueSql("SYSUTCDATETIME()");

        // Una sola abierta por filial y día. InMemory no aplica filtros: el servicio lo comprueba
        // antes; este índice es el resguardo ante dos pantallas a la vez.
        b.HasIndex(x => new { x.Fecha, x.UbicacionId }).IsUnique()
            .HasFilter("[Atendida] = 0")
            .HasDatabaseName("UX_SolicitudesViajeEmergencia_Abierta");

        b.HasOne(x => x.Ubicacion).WithMany().HasForeignKey(x => x.UbicacionId).OnDelete(DeleteBehavior.Restrict);
    }
}
