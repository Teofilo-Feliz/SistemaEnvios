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
        b.Property(x => x.CodigoEntregaSede).HasMaxLength(8);
        // DATETIME2(7) NULL, como las demás fechas de la tabla (20261130_ConfirmacionEntregaSede.sql).
        b.Property(x => x.FechaCodigoEntregaSede);
        // Quién tomó el QR del lote en la sede (20261204_QrDeUnSoloUso.sql): UNIQUEIDENTIFIER NULL,
        // NVARCHAR(200) NULL y DATETIME2(7) NULL.
        b.Property(x => x.NombreEscaneoSede).HasMaxLength(200);
        // El vehículo del plan sellado en el tramo (20261208_VehiculoEnTramo.sql): INT NULL y
        // NVARCHAR(15) NULL; las filas de antes quedan sin vehículo.
        b.Property(x => x.PlacaVehiculoAlMomento).HasMaxLength(15);
        b.HasIndex(x => x.VehiculoId)
            .HasDatabaseName("IX_AsignacionesChofer_Vehiculo")
            .HasFilter("[VehiculoId] IS NOT NULL");

        // Un token por entrega y un solo tramo vivo por envío: la base lo garantiza aunque el
        // código se equivoque o dos peticiones lleguen a la vez.
        b.HasIndex(x => x.TokenQr).IsUnique();
        b.HasIndex(x => x.EnvioId).IsUnique().HasFilter("[Activa] = 1");
        b.HasIndex(x => new { x.ChoferInternoId, x.Activa });
        b.HasIndex(x => x.TokenSalida).HasFilter("[TokenSalida] IS NOT NULL");
        // Transportación busca el lote que el chofer entregó en la sede por el token del QR o por
        // el código corto. No son únicos: todas las asignaciones del lote comparten los dos. El
        // código solo se busca mientras la asignación sigue activa (20261130_ConfirmacionEntregaSede.sql).
        b.HasIndex(x => x.TokenEntregaSede)
            .HasDatabaseName("IX_AsignacionesChofer_TokenEntregaSede")
            .HasFilter("[TokenEntregaSede] IS NOT NULL");
        b.HasIndex(x => x.CodigoEntregaSede)
            .HasDatabaseName("IX_AsignacionesChofer_CodigoEntregaSede")
            .HasFilter("[CodigoEntregaSede] IS NOT NULL AND [Activa] = 1");

        // Solo Envio borra en cascada. Transporte también cuelga de Envio en cascada, y SQL Server
        // no admite dos caminos de cascada hacia la misma tabla.
        b.HasOne(x => x.Envio).WithMany(x => x.AsignacionesChofer).HasForeignKey(x => x.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Transporte).WithMany().HasForeignKey(x => x.TransporteId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.ChoferInterno).WithMany().HasForeignKey(x => x.ChoferInternoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.EntregadoPorChofer).WithMany().HasForeignKey(x => x.EntregadoPorChoferInternoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.EstadoOrigen).WithMany().HasForeignKey(x => x.EstadoOrigenId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Incidencia).WithMany().HasForeignKey(x => x.IncidenciaId).OnDelete(DeleteBehavior.NoAction);
        // Los vehículos se deshabilitan, no se borran: sin cascada.
        b.HasOne(x => x.Vehiculo).WithMany().HasForeignKey(x => x.VehiculoId)
            .HasConstraintName("FK_AsignacionesChofer_Vehiculos").OnDelete(DeleteBehavior.NoAction);
    }
}
