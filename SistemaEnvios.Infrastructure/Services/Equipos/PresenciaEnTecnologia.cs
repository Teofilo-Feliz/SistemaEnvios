using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Físicamente en Tecnología y libre: está donde dice su ubicación guardada
/// (<see cref="PresenciaDeEquipos.Presente"/>), esa ubicación es Tecnología y no está reservado en
/// ningún envío. Es la condición para asignarlo a una filial, quitarlo de ella o descartarlo.
/// </summary>
public static class PresenciaEnTecnologia
{
    public static Expression<Func<Equipo, bool>> Expresion(SistemaEnviosDbContext db) =>
        Expresion(db, null);

    /// <summary>
    /// Igual que <see cref="Expresion(SistemaEnviosDbContext)"/>, pero la reserva del envío
    /// <paramref name="exceptoEnvioId"/> no cuenta: al editar un envío sus propios equipos siguen
    /// ofreciéndose.
    /// </summary>
    public static Expression<Func<Equipo, bool>> Expresion(SistemaEnviosDbContext db, int? exceptoEnvioId)
    {
        var presente = PresenciaDeEquipos.Presente(db);
        // Con exceptoEnvioId null, `int != null` es siempre verdadero (en C# y en la traducción de EF,
        // que compensa el null): cuenta toda reserva, que es la regla sin excepción.
        Expression<Func<Equipo, bool>> libreEnTecnologia = x =>
            x.UbicacionActual.Tipo == TipoUbicacionEnum.Tecnologia
            && !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId && r.EnvioId != exceptoEnvioId);
        var x = Expression.Parameter(typeof(Equipo), "x");
        var cuerpo = Expression.AndAlso(Expression.Invoke(presente, x), Expression.Invoke(libreEnTecnologia, x));
        return Expression.Lambda<Func<Equipo, bool>>(
            new PresenciaDeEquipos.ExpandirInvocaciones().Visit(cuerpo), x);
    }

    /// <summary>
    /// Success si todos los equipos están físicamente en Tecnología y libres; si no, Conflict
    /// diciendo dónde está el primero (en el orden pedido) que no lo está.
    /// </summary>
    public static async Task<Result> VerificarAsync(
        SistemaEnviosDbContext db, IReadOnlyCollection<int> equipoIds, CancellationToken ct)
    {
        var ids = equipoIds.Distinct().ToArray();
        if (ids.Length == 0) return Result.Success();

        var cumplen = await db.Equipos.AsNoTracking()
            .Where(x => ids.Contains(x.EquipoId))
            .Where(Expresion(db))
            .Select(x => x.EquipoId)
            .ToListAsync(ct);

        var noCumplen = ids.Where(id => !cumplen.Contains(id)).ToArray();
        if (noCumplen.Length == 0) return Result.Success();
        var primero = noCumplen[0];

        var equipo = await db.Equipos.AsNoTracking()
            .Where(x => x.EquipoId == primero)
            .Select(x => new
            {
                x.EquipoId,
                x.CodigoActivo,
                x.NumeroSerie,
                UbicacionTipo = x.UbicacionActual.Tipo,
                UbicacionNombre = x.UbicacionActual.Nombre,
                Reserva = db.ReservasEquipoEnvio
                    .Where(r => r.EquipoId == x.EquipoId)
                    .Select(r => new
                    {
                        r.Envio.NumeroEnvio,
                        Estado = r.Envio.EstadoEnvio.Codigo,
                        DestinoNombre = r.Envio.UbicacionDestino.Nombre,
                        DestinoTipo = r.Envio.UbicacionDestino.Tipo
                    })
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (equipo is null)
            return Result.Failure("El equipo no existe.", ErrorType.NotFound);

        string donde;
        var reserva = equipo.Reserva;
        if (reserva is null)
            donde = equipo.UbicacionTipo == TipoUbicacionEnum.Filial
                ? $"en la filial {equipo.UbicacionNombre}"
                : $"en {equipo.UbicacionNombre}";
        else if (EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(reserva.Estado))
            // Todavía no salió de su origen: si es una filial, ahí está; si es Tecnología, está
            // apartado para ese envío.
            donde = equipo.UbicacionTipo == TipoUbicacionEnum.Filial
                ? $"en la filial {equipo.UbicacionNombre}"
                : $"reservado en el envío {reserva.NumeroEnvio}";
        else if (EstadoEnvioCodigos.EquiposEnTransportacion.Contains(reserva.Estado))
            donde = "en Transportación";
        else if (EstadoEnvioCodigos.EquiposEnDestino.Contains(reserva.Estado))
            // Ya llegó a su destino: a una filial, o a Tecnología pero sin recibir aún.
            donde = reserva.DestinoTipo == TipoUbicacionEnum.Filial
                ? $"en la filial {reserva.DestinoNombre}"
                : $"reservado en el envío {reserva.NumeroEnvio}";
        else
            donde = $"en camino hacia {reserva.DestinoNombre}";

        var nombre = equipo.CodigoActivo ?? equipo.NumeroSerie ?? $"#{equipo.EquipoId}";
        return Result.Failure($"El equipo {nombre} no está disponible en Tecnología: está {donde}.", ErrorType.Conflict);
    }
}
