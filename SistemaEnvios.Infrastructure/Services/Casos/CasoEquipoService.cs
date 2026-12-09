using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;

namespace SistemaEnvios.Infrastructure.Services.Casos;

/// <summary>
/// Un caso es la vida de un equipo fuera de su filial por un mismo asunto: abre cuando el
/// equipo sale y cierra cuando esa misma filial lo recibe conforme, o cuando Tecnología lo quita de la filial o lo descarta.
/// Mientras siga abierto, todo movimiento del equipo hereda su ticket.
///
/// El cierre se sella en la fila de apertura en el momento en que ocurre. La alternativa era
/// deducirlo en cada consulta a partir de recepciones y direcciones, y entonces "¿este equipo
/// tiene caso abierto?" — que se pregunta en cada envío — dependería de reconstruir su historia.
/// </summary>
public sealed class CasoEquipoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext userContext,
    IAlcanceEnvios alcance) : ICasoEquipoService
{
    public async Task<CasoAbiertoResponse?> BuscarAbiertoAsync(int equipoId, CancellationToken cancellationToken = default)
    {
        var apertura = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EquipoId == equipoId
                        && x.EnvioEquipoOrigenId == null
                        && x.FechaCierreCaso == null)
            .OrderByDescending(x => x.EnvioEquipoId)
            .Select(x => new
            {
                x.EnvioEquipoId,
                x.NumeroTicket,
                x.FechaCreacion,
                // La filial del caso es la que participa en la apertura: el origen cuando el
                // equipo sale hacia Tecnología, el destino cuando es una asignación inicial.
                FilialId = x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                    ? x.Envio.UbicacionOrigenId
                    : x.Envio.UbicacionDestinoId
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (apertura is null) return null;

        var movimientos = await db.EnvioEquipos.AsNoTracking()
            .CountAsync(x => x.EnvioEquipoId == apertura.EnvioEquipoId
                             || x.EnvioEquipoOrigenId == apertura.EnvioEquipoId, cancellationToken);

        return new CasoAbiertoResponse(
            apertura.EnvioEquipoId, apertura.NumeroTicket, apertura.FilialId, movimientos, apertura.FechaCreacion);
    }

    /// <summary>
    /// <see cref="BuscarAbiertoAsync"/> para varios equipos a la vez: dos consultas en total en vez
    /// de dos por equipo. Guardar un envío de diez equipos hacía veinte idas y vueltas solo en esto.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, CasoAbiertoResponse?>> BuscarAbiertosAsync(
        IReadOnlyCollection<int> equipoIds, CancellationToken cancellationToken = default)
    {
        var ids = equipoIds.Distinct().ToArray();
        var resultado = ids.ToDictionary(x => x, _ => (CasoAbiertoResponse?)null);
        if (ids.Length == 0) return resultado;

        var aperturas = (await db.EnvioEquipos.AsNoTracking()
                .Where(x => ids.Contains(x.EquipoId)
                            && x.EnvioEquipoOrigenId == null
                            && x.FechaCierreCaso == null)
                .Select(x => new
                {
                    x.EquipoId,
                    x.EnvioEquipoId,
                    x.NumeroTicket,
                    x.FechaCreacion,
                    // Igual que BuscarAbiertoAsync: el origen cuando sale hacia Tecnología, el
                    // destino cuando es una asignación inicial.
                    FilialId = x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                        ? x.Envio.UbicacionOrigenId
                        : x.Envio.UbicacionDestinoId
                })
                .ToListAsync(cancellationToken))
            // Si hubiera más de una abierta, la más reciente, como BuscarAbiertoAsync.
            .GroupBy(x => x.EquipoId)
            .Select(g => g.OrderByDescending(x => x.EnvioEquipoId).First())
            .ToList();
        if (aperturas.Count == 0) return resultado;

        var aperturaIds = aperturas.Select(x => x.EnvioEquipoId).ToArray();
        var movimientos = await db.EnvioEquipos.AsNoTracking()
            .Where(x => aperturaIds.Contains(x.EnvioEquipoId)
                        || (x.EnvioEquipoOrigenId != null && aperturaIds.Contains(x.EnvioEquipoOrigenId.Value)))
            .GroupBy(x => x.EnvioEquipoOrigenId ?? x.EnvioEquipoId)
            .Select(g => new { Apertura = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Apertura, x => x.Total, cancellationToken);

        foreach (var a in aperturas)
            resultado[a.EquipoId] = new CasoAbiertoResponse(
                a.EnvioEquipoId, a.NumeroTicket, a.FilialId, movimientos.GetValueOrDefault(a.EnvioEquipoId), a.FechaCreacion);
        return resultado;
    }

    public async Task<Result<CasoAbiertoResponse?>> ConsultarDeEquipoAsync(
        int equipoId, CancellationToken cancellationToken = default)
    {
        var alcanzable = await (await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), cancellationToken))
            .AnyAsync(x => x.EquipoId == equipoId, cancellationToken);
        if (!alcanzable)
            return Result<CasoAbiertoResponse?>.Failure(
                "El equipo no está dentro de su alcance.", ErrorType.Forbidden);

        return Result<CasoAbiertoResponse?>.Success(await BuscarAbiertoAsync(equipoId, cancellationToken));
    }

    /// <summary>
    /// Sella el cierre en la apertura. Es idempotente a propósito: la recepción conforme y un
    /// cierre desde Inventario podrían llegar en cualquier orden, y el primer motivo es el que vale.
    /// </summary>
    /// <remarks>
    /// "En cualquier orden" incluye a la vez, y ahí la comprobación de arriba no alcanza: las dos
    /// peticiones leen el caso abierto y las dos escriben.
    /// </remarks>
    public async Task<Result> CerrarAsync(
        int envioEquipoAperturaId, string motivo, Guid usuarioId, CancellationToken cancellationToken = default)
    {
        var apertura = await db.EnvioEquipos
            .FirstOrDefaultAsync(x => x.EnvioEquipoId == envioEquipoAperturaId, cancellationToken);
        if (apertura is null) return Result.Failure("El movimiento de apertura no existe.", ErrorType.NotFound);
        if (apertura.EnvioEquipoOrigenId is not null)
            return Result.Failure("Solo el movimiento que abrió el caso puede cerrarlo.", ErrorType.Validation);
        if (apertura.FechaCierreCaso is not null) return Result.Success();

        apertura.FechaCierreCaso = DateTime.UtcNow;
        apertura.MotivoCierreCaso = motivo;
        apertura.FechaModificacion = DateTime.UtcNow;
        apertura.UsuarioModificacionId = usuarioId;
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var cerrado = await db.EnvioEquipos.AsNoTracking()
                .Where(x => x.EnvioEquipoId == envioEquipoAperturaId)
                .Select(x => x.FechaCierreCaso)
                .FirstOrDefaultAsync(cancellationToken);

            if (cerrado is not null) return Result.Success();

            return Result.Failure(
                "El caso del equipo fue modificado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }
        return Result.Success();
    }

    /// <summary>
    /// El inventario de Tecnología para armar un envío hacia una filial.
    /// </summary>
    /// <remarks>
    /// Antes el formulario pedía los cien primeros equipos de la sede sin filtro ninguno y los
    /// pintaba en un desplegable plano. Con cien equipos arriba, el ciento uno no aparecía y
    /// nadie se enteraba; y para encontrar el de una filial había que reconocerlo por el serial.
    ///
    /// Salen los equipos activos asignados a una filial (<c>UbicacionAsignadaId</c>), físicamente
    /// en Tecnología y libres (<see cref="PresenciaEnTecnologia"/>). Lo que no tiene filial se
    /// asigna por «Asignar a filial» (módulo de Equipos).
    ///
    /// Cada equipo trae el ticket de su caso abierto, que es como la filial lo llama: dos
    /// máquinas del mismo modelo no se distinguen de otra forma. Sin caso abierto viene null y el
    /// formulario pide uno nuevo.
    /// </remarks>
    public async Task<Result<PaginaResponse<EquipoEnTecnologiaResponse>>> ListarEquiposEnTecnologiaAsync(
        ConsultarEquiposEnTecnologiaRequest request, CancellationToken cancellationToken = default)
    {
        if (!(await alcance.ResolverPerfilAsync(cancellationToken)).EsTecnologia())
            return Result<PaginaResponse<EquipoEnTecnologiaResponse>>.Failure(
                "Solo Tecnología puede consultar el inventario de la sede para armar un envío.",
                ErrorType.Forbidden);

        // Físicamente en Tecnología y libre (el que ya va con el chofer sigue "en Tecnología" en la
        // base, pero no está aquí); la reserva del envío que se edita no cuenta.
        var query = db.Equipos.AsNoTracking()
            .Where(x => x.UbicacionAsignadaId != null
                        && x.EstadoInventario == EstadoInventarioEquipoEnum.Activo)
            .Where(PresenciaEnTecnologia.Expresion(db, request.ExceptoEnvioId));

        if (request.FilialId is int filial)
            query = query.Where(x => x.UbicacionAsignadaId == filial);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = request.Search.Trim();
            query = query.Where(x =>
                db.EnvioEquipos.Any(e => e.EquipoId == x.EquipoId
                                         && e.EnvioEquipoOrigenId == null
                                         && e.FechaCierreCaso == null
                                         && e.NumeroTicket.Contains(termino)) ||
                (x.NumeroSerie != null && x.NumeroSerie.Contains(termino)) ||
                (x.CodigoActivo != null && x.CodigoActivo.Contains(termino)) ||
                x.Marca.Contains(termino) ||
                x.Modelo.Contains(termino));
        }

        var pagina = await query
            .OrderBy(x => x.NumeroSerie)
            .ThenBy(x => x.EquipoId)
            .PaginarAsync(request, x => new EquipoEnTecnologiaResponse(
                x.EquipoId,
                x.NumeroSerie,
                x.CodigoActivo,
                x.Marca,
                x.Modelo,
                x.TipoEquipoId,
                // Ticket del caso abierto (el más reciente, como BuscarAbiertoAsync); sin caso, null.
                db.EnvioEquipos
                    .Where(e => e.EquipoId == x.EquipoId
                                && e.EnvioEquipoOrigenId == null
                                && e.FechaCierreCaso == null)
                    .OrderByDescending(e => e.EnvioEquipoId)
                    .Select(e => e.NumeroTicket)
                    .FirstOrDefault(),
                x.UbicacionAsignadaId!.Value), cancellationToken);

        return Result<PaginaResponse<EquipoEnTecnologiaResponse>>.Success(pagina);
    }

    /// <summary>
    /// Los equipos de la filial que salieron y no han vuelto. Misma consulta que el número
    /// "fuera, con caso abierto" del tablero de la filial, para que la lista cuadre con él.
    /// </summary>
    /// <remarks>
    /// El estado del equipo es el del envío de su movimiento más reciente dentro del caso: la ida
    /// a Tecnología mientras no vuelva a moverse, la vuelta cuando ya viene de regreso.
    /// </remarks>
    public async Task<Result<PaginaResponse<EquipoFueraDeFilialResponse>>> ListarFueraDeMiFilialAsync(
        ConsultarEquiposFueraRequest request, CancellationToken cancellationToken = default)
    {
        if (await alcance.ResolverPerfilAsync(cancellationToken) != PerfilAlcance.Filial)
            return Result<PaginaResponse<EquipoFueraDeFilialResponse>>.Failure(
                "Esta lista es de las filiales; su usuario no pertenece a una.", ErrorType.Forbidden);
        var mapeada = await alcance.VerificarFilialMapeadaAsync(cancellationToken);
        if (mapeada.IsFailure)
            return Result<PaginaResponse<EquipoFueraDeFilialResponse>>.Failure(mapeada.Error!, mapeada.ErrorType);

        var filtro = FiltroAvanzadoCasos.Construir(request.Filtro, db);
        if (filtro.IsFailure)
            return Result<PaginaResponse<EquipoFueraDeFilialResponse>>.Failure(filtro.Error!, filtro.ErrorType);

        var filialExternaId = userContext.AffiliateId!.Value;
        var filialId = await db.Ubicaciones.AsNoTracking()
            .Where(x => x.FilialExternaId == filialExternaId)
            .Select(x => x.UbicacionId)
            .FirstAsync(cancellationToken);

        // Mismo criterio que el tablero: el que espera al chofer sigue en el local, no está fuera.
        var salieron = db.Equipos.Where(PresenciaDeEquipos.FueraDeSuFilial(db));
        var query = db.EnvioEquipos.AsNoTracking().Where(x =>
            x.EnvioEquipoOrigenId == null &&
            x.FechaCierreCaso == null &&
            salieron.Any(e => e.EquipoId == x.EquipoId) &&
            (x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                ? x.Envio.UbicacionOrigenId
                : x.Envio.UbicacionDestinoId) == filialId);
        if (filtro.Value is { } condicion) query = query.Where(condicion);

        // Primero la página de casos con el id de su último movimiento; después, de una sola vez,
        // el envío y el estado de esos movimientos.
        var pagina = await query
            .OrderBy(x => x.FechaCreacion).ThenBy(x => x.EnvioEquipoId)
            .PaginarAsync(request, x => new
            {
                x.EquipoId,
                x.Equipo.NumeroSerie,
                x.Equipo.CodigoActivo,
                x.Equipo.Marca,
                x.Equipo.Modelo,
                TipoEquipo = x.Equipo.TipoEquipo.Nombre,
                x.NumeroTicket,
                x.FechaCreacion,
                UltimoMovimientoId = db.EnvioEquipos
                    .Where(y => y.EnvioEquipoId == x.EnvioEquipoId || y.EnvioEquipoOrigenId == x.EnvioEquipoId)
                    .Max(y => y.EnvioEquipoId)
            }, cancellationToken);

        var ultimos = pagina.Items.Select(x => x.UltimoMovimientoId).ToList();
        var envios = await db.EnvioEquipos.AsNoTracking()
            .Where(x => ultimos.Contains(x.EnvioEquipoId))
            .Select(x => new
            {
                x.EnvioEquipoId,
                x.EnvioId,
                x.Envio.NumeroEnvio,
                x.Envio.EstadoEnvio.Codigo,
                // Mismo criterio que el historial del equipo (EquipoService.ListarViajesAsync): un
                // envío terminado es un movimiento pasado y conserva el nombre que tenía al llegar.
                Nombre = x.Envio.EstadoEnvio.EsFinal
                    ? x.Envio.HistorialEstados
                        .Where(h => h.EstadoEnvioId == x.Envio.EstadoEnvioId)
                        .OrderByDescending(h => h.Fecha).ThenByDescending(h => h.HistorialEstadoEnvioId)
                        .Select(h => h.NombreEstado)
                        .FirstOrDefault() ?? x.Envio.EstadoEnvio.Nombre
                    : x.Envio.EstadoEnvio.Nombre,
                x.Envio.Direccion
            })
            .ToDictionaryAsync(x => x.EnvioEquipoId, cancellationToken);

        var hoy = DateTime.UtcNow;
        var items = pagina.Items.Select(x =>
        {
            var envio = envios[x.UltimoMovimientoId];
            return new EquipoFueraDeFilialResponse(
                x.EquipoId, x.NumeroSerie, x.CodigoActivo, x.Marca, x.Modelo, x.TipoEquipo, x.NumeroTicket,
                x.FechaCreacion, Math.Max(0, (int)(hoy - x.FechaCreacion).TotalDays),
                envio.EnvioId, envio.NumeroEnvio, envio.Codigo, envio.Nombre, (int)envio.Direccion);
        }).ToList();

        return Result<PaginaResponse<EquipoFueraDeFilialResponse>>.Success(
            PaginaResponse<EquipoFueraDeFilialResponse>.Crear(items, request, pagina.TotalItems));
    }
}
