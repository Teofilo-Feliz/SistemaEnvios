using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Persistence;

/// <summary>
/// Sella cada movimiento nuevo del historial con el nombre que su estado tiene en ese momento
/// (HistorialEstadoEnvio.NombreEstado). Así el historial no cambia cuando el Global renombra un
/// estado después.
/// </summary>
/// <remarks>
/// Se hace al guardar y no en cada inserción porque hay varias (MaquinaEstados, EnvioService al
/// crear y al editar, EstadoEnvioService, CierreRecepcion) y ninguna tiene por qué saber del nombre:
/// la que se agregue mañana queda sellada igual. No pisa un nombre ya puesto. Sin estado: se
/// registra como singleton y lo comparten todos los contextos del pool.
/// </remarks>
public sealed class SelloNombreEstadoInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } contexto)
        {
            var pendientes = Pendientes(contexto);
            if (pendientes.Count > 0)
            {
                var ids = IdsSinNombre(contexto, pendientes);
                var nombres = ids.Count == 0 ? [] : contexto.Set<EstadoEnvio>().AsNoTracking()
                    .Where(x => ids.Contains(x.EstadoEnvioId))
                    .ToDictionary(x => x.EstadoEnvioId, x => x.Nombre);
                Sellar(pendientes, nombres);
            }
        }
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } contexto)
        {
            var pendientes = Pendientes(contexto);
            if (pendientes.Count > 0)
            {
                var ids = IdsSinNombre(contexto, pendientes);
                var nombres = ids.Count == 0 ? [] : await contexto.Set<EstadoEnvio>().AsNoTracking()
                    .Where(x => ids.Contains(x.EstadoEnvioId))
                    .ToDictionaryAsync(x => x.EstadoEnvioId, x => x.Nombre, cancellationToken);
                Sellar(pendientes, nombres);
            }
        }
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static List<HistorialEstadoEnvio> Pendientes(DbContext contexto) =>
        [.. contexto.ChangeTracker.Entries<HistorialEstadoEnvio>()
            .Where(x => x.State == EntityState.Added && string.IsNullOrWhiteSpace(x.Entity.NombreEstado))
            .Select(x => x.Entity)];

    /// <summary>
    /// Primero lo que ya está en memoria: la navegación del movimiento o el estado que la operación
    /// cargó (MaquinaEstados y la recepción lo tienen rastreado). Solo lo que falte va a la base.
    /// </summary>
    private static List<int> IdsSinNombre(DbContext contexto, List<HistorialEstadoEnvio> pendientes)
    {
        var enMemoria = contexto.ChangeTracker.Entries<EstadoEnvio>()
            .GroupBy(x => x.Entity.EstadoEnvioId)
            .ToDictionary(x => x.Key, x => x.First().Entity);
        var faltan = new List<int>();
        foreach (var movimiento in pendientes)
        {
            var estado = movimiento.EstadoEnvio
                ?? (enMemoria.TryGetValue(movimiento.EstadoEnvioId, out var rastreado) ? rastreado : null);
            if (estado is not null && !string.IsNullOrWhiteSpace(estado.Nombre))
                movimiento.NombreEstado = estado.Nombre;
            else
                faltan.Add(movimiento.EstadoEnvioId);
        }
        return [.. faltan.Distinct()];
    }

    private static void Sellar(List<HistorialEstadoEnvio> pendientes, Dictionary<int, string> nombres)
    {
        foreach (var movimiento in pendientes)
            if (string.IsNullOrWhiteSpace(movimiento.NombreEstado) && nombres.TryGetValue(movimiento.EstadoEnvioId, out var nombre))
                movimiento.NombreEstado = nombre;
    }
}
