using System.Text.Json;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// El único sitio que anota un movimiento del inventario: la fila del historial
/// (<c>AsignacionesEquipo</c>) y, salvo la carga inicial, el pendiente para GLPI
/// (<c>PendientesSincronizacionGlpi</c>).
/// </summary>
/// <remarks>
/// No guarda: quien llama lo hace en su propio SaveChanges, para que el cambio del equipo, su
/// historial y su pendiente entren o fallen juntos. Ambas filas se enlazan por la navegación al
/// equipo, así sirve también para un equipo recién creado que aún no tiene Id.
/// </remarks>
public static class MovimientoInventario
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void Registrar(
        SistemaEnviosDbContext db,
        Equipo equipo,
        AccionInventarioEnum accion,
        int? anterior,
        int? nueva,
        string? motivo,
        int? envioId,
        Envio? envio,
        Guid usuarioId,
        DateTime fecha)
    {
        db.AsignacionesEquipo.Add(new AsignacionEquipo
        {
            Equipo = equipo,
            UbicacionAnteriorId = anterior,
            UbicacionNuevaId = nueva,
            Accion = accion,
            Motivo = motivo,
            EnvioId = envioId,
            Envio = envio,
            UsuarioId = usuarioId,
            Fecha = fecha
        });

        // La carga inicial refleja lo que GLPI ya sabe: no hay nada que replicarle.
        if (accion == AccionInventarioEnum.CargaInicial) return;

        db.PendientesSincronizacionGlpi.Add(new PendienteSincronizacionGlpi
        {
            Equipo = equipo,
            Operacion = accion,
            // Sin equipoId: en un Alta el equipo aún no tiene Id al armar el JSON. El id lo da la
            // columna EquipoId de esta fila, que EF llena por la navegación al guardar.
            Datos = JsonSerializer.Serialize(new
            {
                codigoActivo = equipo.CodigoActivo,
                numeroSerie = equipo.NumeroSerie,
                glpiItemId = equipo.GlpiItemId,
                glpiItemType = equipo.GlpiItemType,
                ubicacionAnteriorId = anterior,
                ubicacionNuevaId = nueva,
                motivo
            }, Json),
            Estado = EstadoSincronizacionGlpiEnum.Pendiente,
            FechaCreacion = fecha
        });
    }
}
