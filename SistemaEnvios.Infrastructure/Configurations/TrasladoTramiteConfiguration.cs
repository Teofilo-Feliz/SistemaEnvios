using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

/// <summary>Igual que dbo.TrasladosTramite en 20261127_TramiteArchivo.sql.</summary>
public sealed class TrasladoTramiteConfiguration : IEntityTypeConfiguration<TrasladoTramite>
{
    public void Configure(EntityTypeBuilder<TrasladoTramite> b)
    {
        b.ToTable("TrasladosTramite");
        b.HasKey(x => x.TrasladoTramiteId);
        b.Property(x => x.NombreUsuario).HasMaxLength(200).IsRequired();
        b.Property(x => x.MotivoEntregaEnNombre).HasMaxLength(500);

        // Un solo traslado vivo por envío: la base lo garantiza aunque dos personas recojan a la vez.
        b.HasIndex(x => x.EnvioId).IsUnique().HasFilter("[Activo] = 1")
            .HasDatabaseName("UX_TrasladosTramite_EnvioActivo");
        // "Lo que llevo encima": los traslados activos de un usuario.
        b.HasIndex(x => new { x.UsuarioId, x.Activo })
            .HasDatabaseName("IX_TrasladosTramite_Usuario_Activo");

        // Solo Envios, y en cascada, como AsignacionesChofer y EventosCustodia.
        b.HasOne(x => x.Envio).WithMany().HasForeignKey(x => x.EnvioId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_TrasladosTramite_Envios");
    }
}
