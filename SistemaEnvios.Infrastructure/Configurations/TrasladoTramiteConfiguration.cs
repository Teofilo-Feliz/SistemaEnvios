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
        b.Property(x => x.CodigoEntrega).HasMaxLength(8);
        // DATETIME2(7) NULL, como las demás fechas de la tabla (20261201_EntregaTramiteTecnologiaQr.sql).
        b.Property(x => x.FechaCodigoEntrega);
        // Quién tomó el QR del lote en Tecnología (20261204_QrDeUnSoloUso.sql): UNIQUEIDENTIFIER
        // NULL, NVARCHAR(200) NULL y DATETIME2(7) NULL. La RowVersion es para que dos tomas a la vez
        // no se pisen.
        b.Property(x => x.NombreEscaneoEntrega).HasMaxLength(200);
        b.Property(x => x.RowVersion).IsRowVersion();

        // Un solo traslado vivo por envío: la base lo garantiza aunque dos personas recojan a la vez.
        b.HasIndex(x => x.EnvioId).IsUnique().HasFilter("[Activo] = 1")
            .HasDatabaseName("UX_TrasladosTramite_EnvioActivo");
        // "Lo que llevo encima": los traslados activos de un usuario.
        b.HasIndex(x => new { x.UsuarioId, x.Activo })
            .HasDatabaseName("IX_TrasladosTramite_Usuario_Activo");
        // Tecnología busca el lote que Trámite entregó por el token del QR o por el código corto.
        // No son únicos: todos los traslados del lote comparten los dos. El código solo se busca
        // mientras el traslado sigue activo (20261201_EntregaTramiteTecnologiaQr.sql).
        b.HasIndex(x => x.TokenEntrega)
            .HasDatabaseName("IX_TrasladosTramite_TokenEntrega")
            .HasFilter("[TokenEntrega] IS NOT NULL");
        b.HasIndex(x => x.CodigoEntrega)
            .HasDatabaseName("IX_TrasladosTramite_CodigoEntrega")
            .HasFilter("[CodigoEntrega] IS NOT NULL AND [Activo] = 1");

        // Solo Envios, y en cascada, como AsignacionesChofer y EventosCustodia.
        b.HasOne(x => x.Envio).WithMany().HasForeignKey(x => x.EnvioId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_TrasladosTramite_Envios");
    }
}
