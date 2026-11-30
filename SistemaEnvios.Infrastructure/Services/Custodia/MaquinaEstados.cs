using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Cambia el estado de un envío solo si la transición está configurada y activa, y deja el
/// historial. No guarda: quien llama decide la transacción, porque una entrega mueve el estado
/// junto con su asignación y sus eventos, y todo eso tiene que quedar o caer junto.
/// </summary>
public sealed class MaquinaEstados(SistemaEnviosDbContext db)
{
    /// <remarks>
    /// Requiere <c>envio.EstadoEnvio</c> cargado y lo deja apuntando al estado nuevo, para poder
    /// encadenar dos cambios seguidos (RECIBIDO_CHOFER → EN_TRANSITO) en la misma operación.
    /// </remarks>
    public async Task<Result> AplicarAsync(
        Envio envio, string codigoDestino, Guid usuarioId, DateTime fecha, string observaciones, CancellationToken ct)
    {
        var origen = envio.EstadoEnvio
            ?? throw new InvalidOperationException("Cargue envio.EstadoEnvio antes de cambiar el estado.");
        var destino = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.Codigo == codigoDestino && x.Activo, ct);
        var configurada = destino is not null && await db.TransicionesEstadoEnvio.AnyAsync(
            x => x.EstadoOrigenId == origen.EstadoEnvioId && x.EstadoDestinoId == destino.EstadoEnvioId && x.Activo, ct);
        if (!configurada)
            return Result.Failure($"La transición de {origen.Codigo} a {codigoDestino} no está configurada.", ErrorType.Conflict);

        envio.EstadoEnvioId = destino!.EstadoEnvioId;
        envio.EstadoEnvio = destino;
        envio.FechaFinalizacion = destino.EsFinal ? fecha : null;
        envio.FechaModificacion = fecha;
        envio.UsuarioModificacionId = usuarioId;
        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId,
            EstadoEnvioId = destino.EstadoEnvioId,
            UbicacionId = EsLlegada(codigoDestino) ? envio.UbicacionDestinoId : envio.UbicacionOrigenId,
            UsuarioId = usuarioId,
            Fecha = fecha,
            // NVARCHAR(2000): el motivo del usuario (hasta 2000) más el prefijo del sistema no cabía
            // y SQL Server respondía con un error. Se recorta, igual que en EventosCustodia.
            Observaciones = observaciones is { Length: > 2000 } ? observaciones[..1997] + "..." : observaciones,
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        });
        return Result.Success();
    }

    /// <summary>
    /// Si la transición existe y está activa. Para operaciones de varios pasos que tienen que
    /// comprobarlos todos antes de tocar nada.
    /// </summary>
    public async Task<bool> EstaConfiguradaAsync(string codigoOrigen, string codigoDestino, CancellationToken ct) =>
        await db.TransicionesEstadoEnvio.AnyAsync(x => x.Activo
            && x.EstadoOrigen.Codigo == codigoOrigen && x.EstadoOrigen.Activo
            && x.EstadoDestino.Codigo == codigoDestino && x.EstadoDestino.Activo, ct);

    /// <summary>
    /// Los estados de llegada ocurren en el destino. Mismo criterio que
    /// EstadoEnvioService.DeterminarUbicacion, que no lista los finales con incidencia porque esos
    /// solo los fija la recepción, nunca un cambio de estado a mano.
    /// </summary>
    private static bool EsLlegada(string codigo) =>
        codigo is EstadoEnvioCodigos.RecibidoPorTransportacion or EstadoEnvioCodigos.EnEsperaDeTecnologia
            // El chofer ya dejó los equipos en la sede, aunque Transportación no haya confirmado.
            or EstadoEnvioCodigos.PendienteRecepcionTransportacion
            // El tramo de Trámite y Archivo ocurre en la sede, que es el destino de la ida.
            or EstadoEnvioCodigos.RecibidoPorTramiteArchivo or EstadoEnvioCodigos.EntregadoATecnologia
            or EstadoEnvioCodigos.EnProcesoDeRevision or EstadoEnvioCodigos.RecibidoPorTecnologia
            or EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia
            or EstadoEnvioCodigos.PendienteRecepcionFilial or EstadoEnvioCodigos.RecibidoEnFilial
            or EstadoEnvioCodigos.RecibidoEnFilialConIncidencia or EstadoEnvioCodigos.RecepcionValidadaEnFilial;
}
