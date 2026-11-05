using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Crear y reemplazar asignaciones, en un solo sitio: lo usan la entrega al chofer y el cambio de
/// chofer desde el transporte, y las dos tienen que dejar el tramo igual.
/// </summary>
public sealed class EntregasAChofer(SistemaEnviosDbContext db)
{
    public AsignacionChofer Crear(
        Envio envio, Transporte transporte, ChoferInterno chofer, int estadoOrigenId,
        Guid usuarioId, DateTime fecha, int? entregadoPorChoferId = null)
    {
        var asignacion = new AsignacionChofer
        {
            EnvioId = envio.EnvioId,
            TransporteId = transporte.TransporteId,
            ChoferInternoId = chofer.ChoferInternoId,
            ChoferInterno = chofer,
            EstadoOrigenId = estadoOrigenId,
            EntregadoPorUsuarioId = usuarioId,
            EntregadoPorChoferInternoId = entregadoPorChoferId,
            TokenQr = Guid.NewGuid(),
            FechaEntrega = fecha,
            Resultado = ResultadoAsignacionChoferEnum.Pendiente,
            Activa = true
        };
        db.AsignacionesChofer.Add(asignacion);
        return asignacion;
    }

    /// <summary>El token deja de servir: otro chofer va a recibir el envío.</summary>
    public static void Reemplazar(AsignacionChofer asignacion, DateTime fecha, string motivo)
    {
        asignacion.Resultado = ResultadoAsignacionChoferEnum.Reemplazada;
        asignacion.Activa = false;
        asignacion.FechaFin = fecha;
        asignacion.Motivo = motivo;
    }

    /// <summary>
    /// El envío llegó a destino: el tramo del chofer termina. Deja de verlo en "Mis envíos", pierde
    /// el alcance sobre él y el envío queda libre para otra asignación. No guarda.
    /// </summary>
    /// <returns>
    /// La asignación cerrada (o null si el envío no venía con un chofer), y si el propio chofer ya
    /// había marcado la entrega en destino antes de cerrarse.
    /// </returns>
    public static async Task<(AsignacionChofer? Asignacion, bool ChoferMarcoLaEntrega)> FinalizarActivaAsync(
        SistemaEnviosDbContext db, int envioId, DateTime fecha, CancellationToken ct)
    {
        var activa = await db.AsignacionesChofer.FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (activa is null) return (null, false);
        var marcada = activa.FechaEntregaDestino is not null;
        activa.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        activa.Activa = false;
        activa.FechaEntregaDestino ??= fecha;
        activa.FechaFin = fecha;
        return (activa, marcada);
    }

    /// <summary>
    /// Para cambios que deben guardarse en dos pasos dentro de una transacción. El índice único
    /// "una asignación activa por envío" se comprueba fila por fila, así que la vieja tiene que
    /// quedar inactiva en la base antes de insertar la nueva. Va dentro de la estrategia de
    /// ejecución porque la conexión usa reintentos (EnableRetryOnFailure), y con ellos una
    /// transacción abierta a mano no se admite.
    /// </summary>
    public static Task EnTransaccionAsync(SistemaEnviosDbContext db, Func<Task> trabajo, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaccion = await db.Database.BeginTransactionAsync(ct);
            await trabajo();
            await transaccion.CommitAsync(ct);
        });
}

/// <summary>
/// Se lanza dentro de <see cref="EntregasAChofer.EnTransaccionAsync"/> cuando un paso falla después
/// de un primer guardado: salir sin más confirmaría la mitad del trabajo. Al lanzarla, la
/// transacción no llega al commit y se deshace; quien llama la atrapa y devuelve el resultado.
/// </summary>
public sealed class OperacionRevertida(SistemaEnvios.Application.Common.Result resultado)
    : Exception(resultado.Error)
{
    public SistemaEnvios.Application.Common.Result Resultado { get; } = resultado;
}
