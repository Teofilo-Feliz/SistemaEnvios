using System.Linq.Expressions;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Dónde está físicamente un equipo. La ubicación guardada solo se mueve al completar la recepción
/// en el destino, así que no basta: el envío activo del equipo (su reserva) dice si sigue en el
/// origen, va en camino, está en Transportación o ya llegó al destino.
/// </summary>
/// <remarks>
/// Regla única del sistema (la pidieron las filiales): un equipo está donde está físicamente.
/// Fuera de la filial desde que se entrega al chofer; en el destino desde que llega, aunque todavía
/// no lo hayan recibido. La usan el tablero de la filial, "Equipos fuera", "Mis equipos" / Equipos
/// y la ficha del equipo.
/// </remarks>
public static class PresenciaDeEquipos
{
    /// <summary>Quita los que van en un envío que ya salió de su origen (con el chofer o más allá).</summary>
    public static IQueryable<Equipo> SoloLosPresentes(this IQueryable<Equipo> query, SistemaEnviosDbContext db) =>
        query.Where(Presente(db));

    /// <summary>Está donde dice su ubicación guardada: no va en un envío que ya salió de su origen.</summary>
    public static Expression<Func<Equipo, bool>> Presente(SistemaEnviosDbContext db) =>
        x => !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
            && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo));

    /// <summary>En camino: lo tiene el chofer (desde que se le entrega) o el responsable privado.</summary>
    public static Expression<Func<Equipo, bool>> EnCamino(SistemaEnviosDbContext db) =>
        x => db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
            && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo)
            && !EstadoEnvioCodigos.EquiposEnTransportacion.Contains(r.Envio.EstadoEnvio.Codigo)
            && !EstadoEnvioCodigos.EquiposEnDestino.Contains(r.Envio.EstadoEnvio.Codigo));

    /// <summary>En la base de Transportación, de paso hacia su destino.</summary>
    public static Expression<Func<Equipo, bool>> EnTransportacion(SistemaEnviosDbContext db) =>
        x => db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
            && EstadoEnvioCodigos.EquiposEnTransportacion.Contains(r.Envio.EstadoEnvio.Codigo));

    /// <summary>Ya llegó al destino de su envío, pero la recepción no se ha completado.</summary>
    public static Expression<Func<Equipo, bool>> PendienteDeRecibir(SistemaEnviosDbContext db) =>
        x => db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
            && EstadoEnvioCodigos.EquiposEnDestino.Contains(r.Envio.EstadoEnvio.Codigo));

    /// <summary>
    /// Físicamente en la ubicación indicada: está ahí y no ha salido, o llegó ahí en su envío y
    /// falta recibirlo.
    /// </summary>
    public static Expression<Func<Equipo, bool>> FisicamenteEn(SistemaEnviosDbContext db, int ubicacionId) =>
        x => (x.UbicacionActualId == ubicacionId
                && !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                    && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo)))
            || db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                && EstadoEnvioCodigos.EquiposEnDestino.Contains(r.Envio.EstadoEnvio.Codigo)
                && r.Envio.UbicacionDestinoId == ubicacionId);

    /// <summary>Físicamente en una filial cuyo id externo es el indicado (ver <see cref="FisicamenteEn"/>).</summary>
    public static Expression<Func<Equipo, bool>> FisicamenteEnFilial(SistemaEnviosDbContext db, int? filialExternaId) =>
        x => (x.UbicacionActual.FilialExternaId == filialExternaId
                && !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                    && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo)))
            || db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                && EstadoEnvioCodigos.EquiposEnDestino.Contains(r.Envio.EstadoEnvio.Codigo)
                && r.Envio.UbicacionDestino.FilialExternaId == filialExternaId);

    /// <summary>Físicamente en una filial, cualquiera (en su local, o ya llegó a ella).</summary>
    public static Expression<Func<Equipo, bool>> EnSuFilial(SistemaEnviosDbContext db) =>
        x => (x.UbicacionActual.Tipo == TipoUbicacionEnum.Filial
                && !db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                    && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo)))
            || db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                && EstadoEnvioCodigos.EquiposEnDestino.Contains(r.Envio.EstadoEnvio.Codigo)
                && r.Envio.UbicacionDestino.Tipo == TipoUbicacionEnum.Filial);

    /// <summary>
    /// Fuera de su filial: no está físicamente en una filial, y o va en un envío que ya salió (con
    /// el chofer, en Transportación o en Tecnología sin recibir) o tiene un caso abierto (está en
    /// Tecnología esperando volver).
    /// </summary>
    /// <remarks>
    /// Mientras el envío se prepara el equipo sigue en el local: no está fuera. Uno que vuelve y ya
    /// llegó a la filial tampoco, aunque la filial no haya verificado: está ahí.
    /// </remarks>
    public static Expression<Func<Equipo, bool>> FueraDeSuFilial(SistemaEnviosDbContext db)
    {
        var enFilial = EnSuFilial(db);
        Expression<Func<Equipo, bool>> salioOConCaso = x =>
            db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                && !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo))
            || db.EnvioEquipos.Any(e => e.EquipoId == x.EquipoId && e.EnvioEquipoOrigenId == null && e.FechaCierreCaso == null);
        var x = Expression.Parameter(typeof(Equipo), "x");
        var cuerpo = Expression.AndAlso(
            Expression.Not(Expression.Invoke(enFilial, x)),
            Expression.Invoke(salioOConCaso, x));
        return Expression.Lambda<Func<Equipo, bool>>(new ExpandirInvocaciones().Visit(cuerpo), x);
    }

    // EF no traduce Expression.Invoke: se reemplaza cada invocación por el cuerpo de la lambda.
    internal sealed class ExpandirInvocaciones : ExpressionVisitor
    {
        protected override Expression VisitInvocation(InvocationExpression node)
        {
            if (node.Expression is LambdaExpression lambda)
            {
                var cuerpo = lambda.Body;
                for (var i = 0; i < lambda.Parameters.Count; i++)
                    cuerpo = new Reemplazar(lambda.Parameters[i], node.Arguments[i]).Visit(cuerpo);
                return Visit(cuerpo);
            }
            return base.VisitInvocation(node);
        }
    }

    private sealed class Reemplazar(ParameterExpression de, Expression por) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == de ? por : node;
    }
}
