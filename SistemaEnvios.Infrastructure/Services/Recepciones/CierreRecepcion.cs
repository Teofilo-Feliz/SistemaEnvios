using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Recepciones;

/// <summary>
/// Cierre de una recepción con todos sus equipos ya verificados: estado final del envío, historial,
/// fin del tramo del chofer y del traslado de Trámite, ubicación de los equipos, casos y reservas.
/// Vive aparte para que la recepción normal y la confirmación de lo que entrega Trámite cierren
/// igual sin copiar la lógica. No guarda: quien llama decide la transacción.
/// </summary>
internal static class CierreRecepcion
{
    /// <param name="recepcion">Con <c>Envio</c> y <c>Envio.EstadoEnvio</c> cargados y rastreados.</param>
    /// <param name="observacionHistorial">Texto del historial del paso final; null usa el de siempre.</param>
    /// <param name="problemas">
    /// Al recibir del chofer en la filial: quién lo trajo y lo encontrado ya contado ("1 faltante y
    /// 1 dañado"), para el aviso de problema. Null en la recepción de siempre: el aviso cuenta equipos.
    /// </param>
    public static async Task<Result> AplicarAsync(
        SistemaEnviosDbContext db,
        Recepcion recepcion,
        Guid usuarioId,
        DateTime fecha,
        string? observacionHistorial,
        ICasoEquipoService casos,
        CancellationToken ct,
        ProblemasAlRecibir? problemas = null)
    {
        var recepcionId = recepcion.RecepcionId;
        var conIncidencia = await db.RecepcionEquipos.AnyAsync(
            x => x.RecepcionId == recepcionId &&
                 x.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.VerificadoConIncidencia,
            ct);
        // El estado dice cómo llegó. Marcarlo solo en la recepción obligaba a abrirla para
        // enterarse de que algo vino mal, y quien mira la lista necesita verlo ahí.
        var codigoFinal = recepcion.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
            ? (conIncidencia ? EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia : EstadoEnvioCodigos.RecibidoPorTecnologia)
            : (conIncidencia ? EstadoEnvioCodigos.RecibidoEnFilialConIncidencia : EstadoEnvioCodigos.RecibidoEnFilial);
        var estadoFinal = await db.EstadosEnvio.FirstOrDefaultAsync(
            x => x.Codigo == codigoFinal && x.Activo && x.EsFinal,
            ct);

        if (estadoFinal is null)
            return Result.Failure("El estado final del flujo no se encuentra configurado.", ErrorType.Conflict);

        var transicionPermitida = await db.TransicionesEstadoEnvio.AnyAsync(
            x => x.EstadoOrigenId == recepcion.Envio.EstadoEnvioId &&
                 x.EstadoDestinoId == estadoFinal.EstadoEnvioId && x.Activo,
            ct);
        // Si llegó hasta aquí, el estado ya admitió verificar los equipos: lo que falta es el paso
        // en la configuración del flujo (TransicionesEstadoEnvio), no algo del envío. Se nombra,
        // porque "el estado no lo permite" mandaba a buscar el problema en el sitio equivocado.
        if (!transicionPermitida)
            return Result.Failure(
                $"El flujo no tiene configurado el paso de \"{recepcion.Envio.EstadoEnvio.Nombre}\" a " +
                $"\"{estadoFinal.Nombre}\", así que la recepción no se puede completar. " +
                "Avise al administrador del sistema.",
                ErrorType.Conflict);

        recepcion.EstadoRecepcion = conIncidencia
            ? EstadoRecepcionEnum.CompletadaConIncidencia
            : EstadoRecepcionEnum.Completada;
        recepcion.UsuarioQueRecibioId = usuarioId;
        recepcion.FechaRecepcion = fecha;
        recepcion.FechaModificacion = fecha;
        recepcion.UsuarioModificacionId = usuarioId;

        // Si un chofer traía el envío, su tramo termina con la recepción. Si él no marcó la entrega
        // (la olvidó, o su flota no tenía datos), queda dicho que la anotó quien recibió.
        var (tramo, choferMarco) = await Custodia.EntregasAChofer.FinalizarActivaAsync(db, recepcion.EnvioId, fecha, ct);
        if (tramo is not null && !choferMarco)
            new Custodia.RegistroCustodia(db).Registrar(recepcion.EnvioId, TiposEventoCustodia.EntregaEnDestino, usuarioId,
                fecha, tramo.AsignacionChoferId, tramo.ChoferInternoId,
                observaciones: "Registrada por la filial al recibir.");
        // Lo mismo con Trámite y Archivo: Tecnología ya verificó, así que nadie de Trámite responde
        // más por el envío.
        var traslado = await db.TrasladosTramite
            .FirstOrDefaultAsync(x => x.EnvioId == recepcion.EnvioId && x.Activo, ct);
        if (traslado is not null) traslado.Activo = false;
        recepcion.Envio.EstadoEnvioId = estadoFinal.EstadoEnvioId;
        recepcion.Envio.FechaFinalizacion = fecha;
        recepcion.Envio.FechaModificacion = fecha;
        recepcion.Envio.UsuarioModificacionId = usuarioId;

        // El caso se cierra cuando el equipo vuelve a su filial y llega bien. Con incidencia
        // sigue abierto: el asunto no se resolvió y la vuelta siguiente hereda su ticket.
        if (!conIncidencia && recepcion.Envio.Direccion == DireccionEnvioEnum.HaciaFilial)
        {
            var equiposDelEnvio = await db.EnvioEquipos.AsNoTracking()
                .Where(x => x.EnvioId == recepcion.EnvioId)
                .Select(x => x.EquipoId)
                .ToListAsync(ct);

            foreach (var equipoId in equiposDelEnvio)
            {
                var caso = await casos.BuscarAbiertoAsync(equipoId, ct);
                if (caso is not null)
                    await casos.CerrarAsync(
                        caso.EnvioEquipoAperturaId, "Recibido conforme en la filial.", usuarioId, ct);
            }
        }

        // Con incidencia en la filial: Transportación (tramo de su chofer) y Tecnología (el caso
        // sigue abierto) se enteran al momento, como con el problema al recibir en la sede.
        if (conIncidencia && recepcion.Envio.Direccion == DireccionEnvioEnum.HaciaFilial)
        {
            var conProblema = await db.RecepcionEquipos.CountAsync(x => x.RecepcionId == recepcionId
                && x.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.VerificadoConIncidencia, ct);
            var filial = await db.Ubicaciones.AsNoTracking()
                .Where(x => x.UbicacionId == recepcion.Envio.UbicacionDestinoId)
                .Select(x => x.Nombre).SingleAsync(ct);
            db.Notificaciones.AddRange(Custodia.AvisosDeCustodia.ProblemaEnRecepcionFilial(
                recepcion.Envio, filial, conProblema, fecha, problemas?.Chofer, problemas?.Resumen));
        }

        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = recepcion.EnvioId,
            EstadoEnvioId = estadoFinal.EstadoEnvioId,
            UbicacionId = recepcion.Envio.UbicacionDestinoId,
            UsuarioId = usuarioId,
            Fecha = fecha,
            Observaciones = observacionHistorial ?? (conIncidencia
                ? "Recepción completada con incidencia."
                : "Recepción completada."),
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        });

        // Un equipo reportado como faltante que tampoco llegó (con incidencia) no está en el destino:
        // se queda donde se le vio por última vez.
        var equiposRecibidos = await db.EnvioEquipos
            .Where(x => x.EnvioId == recepcion.EnvioId
                && !(db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante)
                     && db.RecepcionEquipos.Any(r => r.RecepcionId == recepcionId && r.EnvioEquipoId == x.EnvioEquipoId
                         && r.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.VerificadoConIncidencia)))
            .Select(x => x.Equipo)
            .ToListAsync(ct);
        foreach (var equipo in equiposRecibidos)
        {
            equipo.UbicacionActualId = recepcion.Envio.UbicacionDestinoId;
            equipo.FechaModificacion = fecha;
            equipo.UsuarioModificacionId = usuarioId;
        }

        var reservas = await db.ReservasEquipoEnvio
            .Where(x => x.EnvioId == recepcion.EnvioId)
            .ToListAsync(ct);
        db.ReservasEquipoEnvio.RemoveRange(reservas);

        return Result.Success();
    }
}

/// <summary>Lo que se encontró al recibir del chofer en la filial, para el aviso de problema.</summary>
/// <param name="Chofer">Quién lo trajo; null si no venía con chofer.</param>
/// <param name="Resumen">Lo encontrado, ya contado ("1 faltante y 1 dañado"); null si no hubo nada nuevo.</param>
internal sealed record ProblemasAlRecibir(string? Chofer, string? Resumen);
