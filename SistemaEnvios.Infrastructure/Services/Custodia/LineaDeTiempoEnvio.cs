using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// La línea de tiempo de un envío (sus cambios de estado y, entre ellos, los eventos de custodia)
/// y los nombres de quienes la hicieron. No revisa el alcance: eso le toca a quien la pide (el
/// monitor de custodia con el del envío, la ficha del equipo con el del equipo).
/// </summary>
internal static class LineaDeTiempoEnvio
{
    public static async Task<List<LineaDeTiempoItem>> ArmarAsync(
        SistemaEnviosDbContext db, int envioId, bool conEstados, CancellationToken ct)
    {
        // Cada paso con el nombre que su estado tenía entonces, no el de hoy.
        var estados = !conEstados ? [] : await db.HistorialEstadosEnvio.AsNoTracking().Where(x => x.EnvioId == envioId)
            .Select(x => new { x.HistorialEstadoEnvioId, x.Fecha, x.EstadoEnvio.Codigo, Nombre = x.NombreEstado ?? x.EstadoEnvio.Nombre, UsuarioId = (Guid?)x.UsuarioId, x.Observaciones })
            .ToListAsync(ct);
        var eventos = await db.EventosCustodia.AsNoTracking().Where(x => x.EnvioId == envioId)
            .Select(x => new
            {
                x.EventoCustodiaId, x.Fecha, x.Tipo, x.UsuarioId, x.Observaciones, x.Latitud, x.Longitud,
                NombreChofer = x.ChoferInterno != null ? x.ChoferInterno.NombreCompleto
                    : x.Asignacion != null ? x.Asignacion.ChoferInterno.NombreCompleto : null,
                // El vehículo es del tramo: un evento sin asignación no lo tiene.
                PlacaVehiculo = x.Asignacion != null ? x.Asignacion.PlacaVehiculoAlMomento : null,
                Vehiculo = x.Asignacion != null && x.Asignacion.VehiculoId != null
                    ? x.Asignacion.Vehiculo!.Marca + " " + x.Asignacion.Vehiculo.Modelo : null,
            })
            .ToListAsync(ct);
        var nombres = await NombresAsync(db, estados.Select(x => x.UsuarioId).Concat(eventos.Select(x => x.UsuarioId)), ct);

        return estados
            .Select(x => (Orden: 0, Id: (long)x.HistorialEstadoEnvioId,
                Item: new LineaDeTiempoItem(x.Fecha, "ESTADO", x.Codigo, x.Nombre, NombreDe(x.UsuarioId, nombres), x.Observaciones)))
            .Concat(eventos.Select(x => (Orden: 1, Id: x.EventoCustodiaId,
                Item: new LineaDeTiempoItem(x.Fecha, "EVENTO", x.Tipo, TiposEventoCustodia.Titulo(x.Tipo), NombreDe(x.UsuarioId, nombres), x.Observaciones,
                    x.NombreChofer, x.Latitud, x.Longitud, x.PlacaVehiculo, x.Vehiculo))))
            // A igual fecha, primero el estado: el evento lo explica, no lo precede.
            .OrderBy(x => x.Item.Fecha).ThenBy(x => x.Orden).ThenBy(x => x.Id)
            .Select(x => x.Item)
            .ToList();
    }

    public static async Task<Dictionary<Guid, string>> NombresAsync(
        SistemaEnviosDbContext db, IEnumerable<Guid?> usuarios, CancellationToken ct)
    {
        var ids = usuarios.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0) return [];
        // En lotes: un CSV de 50 000 filas puede traer muchos usuarios, y SQL Server limita los parámetros.
        var nombres = new Dictionary<Guid, string>();
        foreach (var lote in ids.Chunk(1000))
            foreach (var u in await db.UsuariosReferencia.AsNoTracking().Where(x => lote.Contains(x.UsuarioExternoId))
                         .Select(x => new { x.UsuarioExternoId, x.NombreCompleto }).ToListAsync(ct))
                nombres[u.UsuarioExternoId] = u.NombreCompleto;
        return nombres;
    }

    /// <summary>
    /// "Sistema" si lo generó el sistema; el nombre si se conoce; si no (por ejemplo, alguien
    /// que intentó escanear y nunca entró a este sistema), el inicio de su identificador.
    /// </summary>
    public static string NombreDe(Guid? usuarioId, IReadOnlyDictionary<Guid, string> nombres) => usuarioId switch
    {
        null => "Sistema",
        Guid id when nombres.TryGetValue(id, out var nombre) => nombre,
        Guid id => $"Usuario {id.ToString("N")[..8]}"
    };
}
