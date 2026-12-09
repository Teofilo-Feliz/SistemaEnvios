using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Configurations;

public sealed class NotificacionLeidaConfiguration : IEntityTypeConfiguration<NotificacionLeida>
{
    public void Configure(EntityTypeBuilder<NotificacionLeida> b)
    {
        b.ToTable("NotificacionesLeidas");
        // La clave empieza por el usuario: la campana pregunta "¿la leí yo?" por cada aviso.
        b.HasKey(x => new { x.UsuarioId, x.NotificacionId });
        // Si se borra el aviso (con su envío), su lectura no tiene sentido.
        b.HasOne(x => x.Notificacion).WithMany().HasForeignKey(x => x.NotificacionId).OnDelete(DeleteBehavior.Cascade);
    }
}
