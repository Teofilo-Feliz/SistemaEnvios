using FluentValidation;
using SistemaEnvios.Application.DTOs.Common;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

public sealed class EquipoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IValidator<CrearEquipoRequest> crearValidator,
    IValidator<ActualizarEquipoRequest> actualizarValidator,
    IUserContext userContext,
    IAlcanceEnvios alcance) : IEquipoService
{
    public async Task<Result<EquipoResponse>> ObtenerAsync(int equipoId, CancellationToken cancellationToken = default)
    {
        var alcanzable = await (await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), cancellationToken))
            .AnyAsync(x => x.EquipoId == equipoId, cancellationToken);
        if (!alcanzable)
            return await db.Equipos.AnyAsync(x => x.EquipoId == equipoId, cancellationToken)
                ? Result<EquipoResponse>.Failure("El equipo no pertenece a su filial.", ErrorType.Forbidden)
                : Result<EquipoResponse>.Failure("El equipo no existe.", ErrorType.NotFound);

        // La misma proyección que el listado: la ficha tiene que decir dónde está igual que la lista.
        var equipo = await db.Equipos.AsNoTracking()
            .Where(x => x.EquipoId == equipoId)
            .Select(Proyeccion())
            .FirstOrDefaultAsync(cancellationToken);

        return equipo is null
            ? Result<EquipoResponse>.Failure("El equipo no existe.", ErrorType.NotFound)
            : Result<EquipoResponse>.Success(equipo);
    }

    public async Task<Result<PaginaResponse<ViajeEquipoResponse>>> ListarViajesAsync(
        int equipoId, ParametrosPaginaSimple request, CancellationToken cancellationToken = default)
    {
        // Mismo alcance que ver la ficha: si puede abrir el equipo, puede ver por dónde anduvo.
        // Se distingue "no existe" de "no le corresponde" para no mandar a nadie a buscar un
        // permiso que no le falta.
        var alcanzable = await (await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), cancellationToken))
            .AnyAsync(x => x.EquipoId == equipoId, cancellationToken);
        if (!alcanzable)
            return await db.Equipos.AnyAsync(x => x.EquipoId == equipoId, cancellationToken)
                ? Result<PaginaResponse<ViajeEquipoResponse>>.Failure("El equipo no pertenece a su filial.", ErrorType.Forbidden)
                : Result<PaginaResponse<ViajeEquipoResponse>>.Failure("El equipo no existe.", ErrorType.NotFound);

        var pagina = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EquipoId == equipoId)
            // Lo último primero: quien abre la ficha quiere saber dónde está ahora.
            .OrderByDescending(x => x.Envio.FechaCreacion).ThenByDescending(x => x.EnvioEquipoId)
            .PaginarAsync(request, x => new ViajeEquipoResponse(
                x.EnvioId,
                x.Envio.NumeroEnvio,
                x.Envio.FechaCreacion,
                x.Envio.UbicacionOrigen.Nombre,
                x.Envio.UbicacionDestino.Nombre,
                x.Envio.EstadoEnvio.Codigo,
                // Un viaje terminado es un movimiento pasado: se lee con el nombre que tenía su estado
                // cuando llegó a él. Uno en curso es el estado de hoy y lleva el nombre vigente.
                x.Envio.EstadoEnvio.EsFinal
                    ? x.Envio.HistorialEstados
                        .Where(h => h.EstadoEnvioId == x.Envio.EstadoEnvioId)
                        .OrderByDescending(h => h.Fecha).ThenByDescending(h => h.HistorialEstadoEnvioId)
                        .Select(h => h.NombreEstado)
                        .FirstOrDefault() ?? x.Envio.EstadoEnvio.Nombre
                    : x.Envio.EstadoEnvio.Nombre,
                x.NumeroTicket,
                x.EnvioEquipoOrigenId == null,
                x.Observaciones), cancellationToken);

        return Result<PaginaResponse<ViajeEquipoResponse>>.Success(pagina);
    }

    public async Task<Result<DetalleViajeEquipoResponse>> ObtenerViajeAsync(
        int equipoId, int envioId, CancellationToken cancellationToken = default)
    {
        // Mismo alcance que el historial: si el viaje aparece en la lista, se puede abrir.
        var alcanzable = await (await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), cancellationToken))
            .AnyAsync(x => x.EquipoId == equipoId, cancellationToken);
        if (!alcanzable)
            return await db.Equipos.AnyAsync(x => x.EquipoId == equipoId, cancellationToken)
                ? Result<DetalleViajeEquipoResponse>.Failure("El equipo no pertenece a su filial.", ErrorType.Forbidden)
                : Result<DetalleViajeEquipoResponse>.Failure("El equipo no existe.", ErrorType.NotFound);

        var viaje = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EquipoId == equipoId && x.EnvioId == envioId)
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new
            {
                x.EnvioEquipoId,
                x.Envio.NumeroEnvio,
                x.Envio.FechaCreacion,
                Origen = x.Envio.UbicacionOrigen.Nombre,
                Destino = x.Envio.UbicacionDestino.Nombre,
                // Igual que en la lista: terminado, con el nombre que tenía su estado al llegar.
                EstadoNombre = x.Envio.EstadoEnvio.EsFinal
                    ? x.Envio.HistorialEstados
                        .Where(h => h.EstadoEnvioId == x.Envio.EstadoEnvioId)
                        .OrderByDescending(h => h.Fecha).ThenByDescending(h => h.HistorialEstadoEnvioId)
                        .Select(h => h.NombreEstado)
                        .FirstOrDefault() ?? x.Envio.EstadoEnvio.Nombre
                    : x.Envio.EstadoEnvio.Nombre,
                CreadoPorId = x.Envio.UsuarioCreacionId,
                x.Observaciones,
                x.NumeroTicket,
                AbiertoEnEnvio = x.Origen == null ? null : x.Origen.Envio.NumeroEnvio,
                x.UsuarioSolicitanteId,
                x.TicketSinValidar,
                x.MotivoRechazoTicket,
                // El caso se cierra en el viaje que lo abrió; uno de vuelta lo lee de ahí.
                FechaCierreCaso = x.Origen == null ? x.FechaCierreCaso : x.Origen.FechaCierreCaso,
                MotivoCierreCaso = x.Origen == null ? x.MotivoCierreCaso : x.Origen.MotivoCierreCaso,
                Recepcion = x.RecepcionEquipo == null ? null : new
                {
                    x.RecepcionEquipo.EstadoRecepcionEquipo,
                    x.RecepcionEquipo.FechaVerificacion,
                    VerificadoPorId = x.RecepcionEquipo.UsuarioModificacionId ?? x.RecepcionEquipo.UsuarioCreacionId,
                    x.RecepcionEquipo.Observaciones,
                    Tecnico = x.RecepcionEquipo.Recepcion.TecnicoAsignadoNombre
                }
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (viaje is null)
            return Result<DetalleViajeEquipoResponse>.Failure("Este equipo no viajó en ese envío.", ErrorType.NotFound);

        var incidencias = await db.Incidencias.AsNoTracking()
            .Where(x => x.EnvioEquipoId == viaje.EnvioEquipoId)
            .OrderBy(x => x.FechaCreacion).ThenBy(x => x.IncidenciaId)
            .Select(x => new
            {
                x.FechaCreacion,
                x.Tipo,
                TipoNombre = x.TipoIncidencia == null ? null : x.TipoIncidencia.Nombre,
                x.Descripcion,
                x.UsuarioCreacionId
            })
            .ToListAsync(cancellationToken);

        // Lo que se hizo con el equipo en el inventario desde este viaje hasta el siguiente: así se
        // ve si al volver lo descartaron, lo quitaron de la filial o lo asignaron a otra.
        var siguiente = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EquipoId == equipoId
                && (x.Envio.FechaCreacion > viaje.FechaCreacion
                    || (x.Envio.FechaCreacion == viaje.FechaCreacion && x.EnvioEquipoId > viaje.EnvioEquipoId)))
            .OrderBy(x => x.Envio.FechaCreacion).ThenBy(x => x.EnvioEquipoId)
            .Select(x => (DateTime?)x.Envio.FechaCreacion)
            .FirstOrDefaultAsync(cancellationToken);
        var movimientos = await db.AsignacionesEquipo.AsNoTracking()
            .Where(x => x.EquipoId == equipoId
                && (x.EnvioId == envioId
                    // Uno ligado a otro envío (la asignación que crea el siguiente) es de ese viaje.
                    || (x.EnvioId == null
                        && x.Fecha >= viaje.FechaCreacion && (siguiente == null || x.Fecha < siguiente))))
            .OrderBy(x => x.Fecha).ThenBy(x => x.AsignacionEquipoId)
            .Select(x => new
            {
                x.Fecha,
                x.Accion,
                Anterior = x.UbicacionAnterior == null ? null : x.UbicacionAnterior.Nombre,
                Nueva = x.UbicacionNueva == null ? null : x.UbicacionNueva.Nombre,
                x.Motivo,
                NumeroEnvio = x.Envio == null ? null : x.Envio.NumeroEnvio,
                x.UsuarioId
            })
            .ToListAsync(cancellationToken);

        var recorrido = await LineaDeTiempoEnvio.ArmarAsync(db, envioId, conEstados: true, cancellationToken);
        var nombres = await LineaDeTiempoEnvio.NombresAsync(db,
            new[] { viaje.CreadoPorId, viaje.UsuarioSolicitanteId, viaje.Recepcion?.VerificadoPorId }
                .Concat(incidencias.Select(x => x.UsuarioCreacionId))
                .Concat(movimientos.Select(x => (Guid?)x.UsuarioId)),
            cancellationToken);
        string? Nombre(Guid? id) => id is null || id == Guid.Empty ? null : LineaDeTiempoEnvio.NombreDe(id, nombres);

        return Result<DetalleViajeEquipoResponse>.Success(new DetalleViajeEquipoResponse(
            envioId,
            viaje.NumeroEnvio,
            viaje.FechaCreacion,
            viaje.Origen,
            viaje.Destino,
            viaje.EstadoNombre,
            Nombre(viaje.CreadoPorId) ?? "Sistema",
            viaje.Observaciones,
            new TicketViajeEquipo(
                viaje.NumeroTicket,
                viaje.AbiertoEnEnvio is null,
                viaje.AbiertoEnEnvio,
                Nombre(viaje.UsuarioSolicitanteId),
                !viaje.TicketSinValidar,
                viaje.MotivoRechazoTicket,
                viaje.FechaCierreCaso,
                viaje.MotivoCierreCaso),
            viaje.Recepcion is null ? null : new RecepcionViajeEquipo(
                viaje.Recepcion.EstadoRecepcionEquipo,
                viaje.Recepcion.FechaVerificacion,
                Nombre(viaje.Recepcion.VerificadoPorId),
                viaje.Recepcion.Observaciones,
                viaje.Recepcion.Tecnico),
            incidencias.Select(x => new IncidenciaViajeEquipo(
                x.FechaCreacion, x.Tipo, x.TipoNombre, x.Descripcion, Nombre(x.UsuarioCreacionId) ?? "Sistema")).ToList(),
            movimientos.Select(x => new MovimientoViajeEquipo(
                x.Fecha, x.Accion, x.Anterior, x.Nueva, x.Motivo, x.NumeroEnvio, Nombre(x.UsuarioId) ?? "Sistema")).ToList(),
            recorrido));
    }

    public async Task<Result<PaginaResponse<EquipoResponse>>> ListarAsync(ConsultarEquiposRequest request, CancellationToken cancellationToken = default)
    {
        var filtro = FiltroAvanzadoEquipos.Construir(request.Filtro, db);
        if (filtro.IsFailure)
            return Result<PaginaResponse<EquipoResponse>>.Failure(filtro.Error!, filtro.ErrorType);

        var query = await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), cancellationToken);
        if (filtro.Value is { } condicion) query = query.Where(condicion);

        // El alcance deja a la filial abrir la ficha de lo que mandó o le viene en camino, pero su
        // lista es lo que tiene físicamente: lo del local y lo que ya llegó a ella aunque falte
        // recibirlo. Lo que salió de ahí no está ahí, aunque su ubicación guardada siga diciéndolo.
        var perfil = await alcance.ResolverPerfilAsync(cancellationToken);
        if (perfil == PerfilAlcance.Filial)
        {
            var filialId = userContext.AffiliateId;
            var enSuLocal = db.Equipos.Where(PresenciaDeEquipos.FisicamenteEnFilial(db, filialId));
            if (!request.IncluirFueraDeFilial)
                query = query.Where(x => enSuLocal.Any(e => e.EquipoId == x.EquipoId));
            else
            {
                // Y los suyos que están fuera, y solo los suyos: los de un caso abierto de esta
                // filial, o los que van en camino en un envío desde o hacia ella. Nunca los de otra.
                var fuera = db.Equipos.Where(PresenciaDeEquipos.FueraDeSuFilial(db));
                query = query.Where(x => enSuLocal.Any(e => e.EquipoId == x.EquipoId)
                    || (fuera.Any(e => e.EquipoId == x.EquipoId)
                        && (db.EnvioEquipos.Any(c => c.EquipoId == x.EquipoId
                                && c.EnvioEquipoOrigenId == null && c.FechaCierreCaso == null
                                && (c.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                                    ? c.Envio.UbicacionOrigen.FilialExternaId
                                    : c.Envio.UbicacionDestino.FilialExternaId) == filialId)
                            || db.ReservasEquipoEnvio.Any(r => r.EquipoId == x.EquipoId
                                && (r.Envio.UbicacionOrigen.FilialExternaId == filialId
                                    || r.Envio.UbicacionDestino.FilialExternaId == filialId)))));
            }
        }
        if (request.UbicacionActualId.HasValue)
            query = query.Where(x => x.UbicacionActualId == request.UbicacionActualId).SoloLosPresentes(db);
        if (request.SoloDisponibles)
        {
            query = query.Where(x => !db.ReservasEquipoEnvio.Any(r =>
                r.EquipoId == x.EquipoId && r.EnvioId != request.ExceptoEnvioId));
            // Una filial solo envía los asignados a ella: el de otra filial que esté en su local no
            // se le ofrece (ReglaAsignacion lo rechazaría al guardar).
            if (perfil == PerfilAlcance.Filial)
            {
                var filialId = userContext.AffiliateId;
                query = query.Where(x => x.UbicacionAsignada != null && x.UbicacionAsignada.FilialExternaId == filialId);
            }
        }
        // La lista oculta los descartados salvo que se pidan; para armar un envío, nunca.
        if (!request.IncluirDadosDeBaja || request.SoloDisponibles)
            query = query.Where(x => x.EstadoInventario != EstadoInventarioEquipoEnum.DadoDeBaja);
        if (request.UbicacionAsignadaId.HasValue)
            query = query.Where(x => x.UbicacionAsignadaId == request.UbicacionAsignadaId);
        if (request.SinFilial)
            query = query.Where(x => x.UbicacionAsignadaId == null);
        if (request.SoloEnTecnologia)
            query = query.Where(PresenciaEnTecnologia.Expresion(db));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = request.Search.Trim();
            query = query.Where(x =>
                (x.NumeroSerie != null && x.NumeroSerie.Contains(termino)) ||
                (x.CodigoActivo != null && x.CodigoActivo.Contains(termino)) ||
                x.Marca.Contains(termino) || x.Modelo.Contains(termino));
        }
        if (request.TipoEquipoId.HasValue) query = query.Where(x => x.TipoEquipoId == request.TipoEquipoId);

        // Para armar un envío (SoloDisponibles) los equipos están en el local y no van en ningún
        // envío: "dónde está" sería siempre el local, y calcularlo son varias subconsultas por fila
        // sobre todo el inventario del origen. Ahí va la proyección liviana.
        var pagina = await query.OrderBy(x => x.Marca).ThenBy(x => x.Modelo).ThenBy(x => x.EquipoId)
            .PaginarAsync(request, request.SoloDisponibles ? ProyeccionBasica : Proyeccion(), cancellationToken);

        return Result<PaginaResponse<EquipoResponse>>.Success(pagina);
    }

    /// <summary>
    /// Un equipo y dónde está físicamente. Desde que sale (se entrega al chofer) hasta que lo
    /// reciben trae el envío en que va, su destino y quién lo lleva (chofer interno o responsable
    /// privado), y en qué tramo está: en camino, en Transportación, o ya en el destino sin recibir.
    /// </summary>
    private static readonly System.Linq.Expressions.Expression<Func<Equipo, EquipoResponse>> ProyeccionBasica =
        x => new EquipoResponse(x.EquipoId, x.CodigoActivo, x.NumeroSerie, x.TipoEquipoId,
            x.UbicacionActualId, x.Marca, x.Modelo, x.Observaciones,
            false, false, null, null, null, false, false,
            x.UbicacionAsignadaId,
            x.UbicacionAsignada == null ? null : x.UbicacionAsignada.Nombre,
            x.EstadoInventario,
            x.ValidadoEnGlpi);

    private System.Linq.Expressions.Expression<Func<Equipo, EquipoResponse>> Proyeccion()
    {
        var fueraDeFilial = db.Equipos.Where(PresenciaDeEquipos.FueraDeSuFilial(db));
        var enCamino = db.Equipos.Where(PresenciaDeEquipos.EnCamino(db));
        var enTransportacion = db.Equipos.Where(PresenciaDeEquipos.EnTransportacion(db));
        var pendienteDeRecibir = db.Equipos.Where(PresenciaDeEquipos.PendienteDeRecibir(db));
        var viajes = db.ReservasEquipoEnvio
            .Where(r => !EstadoEnvioCodigos.EquiposAunEnOrigen.Contains(r.Envio.EstadoEnvio.Codigo));
        return x => new EquipoResponse(x.EquipoId, x.CodigoActivo, x.NumeroSerie, x.TipoEquipoId,
            x.UbicacionActualId, x.Marca, x.Modelo, x.Observaciones,
            fueraDeFilial.Any(e => e.EquipoId == x.EquipoId),
            enCamino.Any(e => e.EquipoId == x.EquipoId),
            viajes.Where(r => r.EquipoId == x.EquipoId).Select(r => r.Envio.UbicacionDestino.Nombre).FirstOrDefault(),
            viajes.Where(r => r.EquipoId == x.EquipoId)
                .Select(r => r.Envio.Transporte == null
                    ? null
                    : r.Envio.Transporte.Interno != null
                        ? r.Envio.Transporte.Interno.NombreChoferAlMomento
                        : r.Envio.Transporte.Privado != null ? r.Envio.Transporte.Privado.NombreResponsable : null)
                .FirstOrDefault(),
            viajes.Where(r => r.EquipoId == x.EquipoId).Select(r => r.Envio.NumeroEnvio).FirstOrDefault(),
            enTransportacion.Any(e => e.EquipoId == x.EquipoId),
            pendienteDeRecibir.Any(e => e.EquipoId == x.EquipoId),
            x.UbicacionAsignadaId,
            x.UbicacionAsignada == null ? null : x.UbicacionAsignada.Nombre,
            x.EstadoInventario,
            x.ValidadoEnGlpi);
    }

    public async Task<Result<int>> CrearAsync(CrearEquipoRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await crearValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result<int>.Failure(validation.ToErrorMessage(), ErrorType.Validation);

        if (userContext.UserId is not Guid usuarioId)
            return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        if (!(await alcance.ResolverPerfilAsync(cancellationToken)).EsTecnologia())
            return Result<int>.Failure(SoloTecnologia, ErrorType.Forbidden);

        var referenciasValidas = await ReferenciasValidasAsync(request.TipoEquipoId, request.UbicacionActualId, cancellationToken);
        if (referenciasValidas.IsFailure)
            return Result<int>.Failure(referenciasValidas.Error!, referenciasValidas.ErrorType);

        // Todo equipo entra al inventario por Tecnología; a una filial llega después, asignado y en un envío.
        if (!await db.Ubicaciones.AnyAsync(x => x.UbicacionId == request.UbicacionActualId
                && x.Tipo == TipoUbicacionEnum.Tecnologia, cancellationToken))
            return Result<int>.Failure("Los equipos nuevos se registran en Tecnología.", ErrorType.Validation);

        var destinoPermitido = await alcance.VerificarUbicacionAsync(request.UbicacionActualId, cancellationToken);
        if (destinoPermitido.IsFailure)
            return Result<int>.Failure(destinoPermitido.Error!, destinoPermitido.ErrorType);

        var codigoActivo = NormalizarOpcional(request.CodigoActivo);
        var numeroSerie = NormalizarOpcional(request.NumeroSerie);
        var unicidad = await ValidarUnicidadAsync(0, codigoActivo, numeroSerie, cancellationToken);
        if (unicidad.IsFailure)
            return Result<int>.Failure(unicidad.Error!, unicidad.ErrorType);

        var equipo = new Equipo
        {
            CodigoActivo = codigoActivo,
            NumeroSerie = numeroSerie,
            TipoEquipoId = request.TipoEquipoId,
            UbicacionActualId = request.UbicacionActualId,
            Marca = request.Marca.Trim(),
            Modelo = request.Modelo.Trim(),
            Observaciones = NormalizarOpcional(request.Observaciones),
            FechaCreacion = DateTime.UtcNow,
            UsuarioCreacionId = usuarioId
        };

        // Nace sin filial asignada y sin validar en GLPI (los valores por omisión de la entidad), y
        // con su historial y su pendiente para GLPI en el mismo guardado.
        db.Equipos.Add(equipo);
        MovimientoInventario.Registrar(db, equipo, AccionInventarioEnum.Alta, null, null, null, null, null,
            usuarioId, equipo.FechaCreacion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<int>.Success(equipo.EquipoId);
    }

    public async Task<Result<bool>> CodigoActivoDisponibleAsync(
        string codigoActivo, int? excluirEquipoId = null, CancellationToken cancellationToken = default)
    {
        var codigo = NormalizarOpcional(codigoActivo);
        // Sin código no hay nada que chocar: la columna admite nulos y el índice único los ignora.
        if (codigo is null) return Result<bool>.Success(true);

        var ocupado = await db.Equipos.AsNoTracking().AnyAsync(
            x => x.CodigoActivo == codigo && (!excluirEquipoId.HasValue || x.EquipoId != excluirEquipoId.Value),
            cancellationToken);

        return Result<bool>.Success(!ocupado);
    }

    public async Task<Result> ActualizarAsync(ActualizarEquipoRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await actualizarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);

        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        if (!(await alcance.ResolverPerfilAsync(cancellationToken)).EsTecnologia())
            return Result.Failure(SoloTecnologia, ErrorType.Forbidden);

        var equipo = await db.Equipos.FindAsync([request.EquipoId], cancellationToken);
        if (equipo is null)
            return Result.Failure("El equipo no existe.", ErrorType.NotFound);

        var origenPermitido = await alcance.VerificarUbicacionAsync(equipo.UbicacionActualId, cancellationToken);
        if (origenPermitido.IsFailure)
            return Result.Failure("El equipo no pertenece a su filial.", origenPermitido.ErrorType);

        // Un equipo está donde está físicamente: su ubicación la mueven los envíos (al recibirlo en
        // el destino), nunca la ficha. Cubre también al reservado en un envío activo. Por eso ya no
        // hace falta comprobar el alcance de una ubicación nueva: no la hay.
        if (equipo.UbicacionActualId != request.UbicacionActualId)
            return Result.Failure("La ubicación de un equipo solo cambia con un envío.", ErrorType.Conflict);

        var referenciasValidas = await ReferenciasValidasAsync(request.TipoEquipoId, request.UbicacionActualId, cancellationToken);
        if (referenciasValidas.IsFailure)
            return referenciasValidas;

        var codigoActivo = NormalizarOpcional(request.CodigoActivo);
        var numeroSerie = NormalizarOpcional(request.NumeroSerie);
        var unicidad = await ValidarUnicidadAsync(request.EquipoId, codigoActivo, numeroSerie, cancellationToken);
        if (unicidad.IsFailure)
            return unicidad;

        equipo.CodigoActivo = codigoActivo;
        equipo.NumeroSerie = numeroSerie;
        equipo.TipoEquipoId = request.TipoEquipoId;
        equipo.Marca = request.Marca.Trim();
        equipo.Modelo = request.Modelo.Trim();
        equipo.Observaciones = NormalizarOpcional(request.Observaciones);
        equipo.FechaModificacion = DateTime.UtcNow;
        equipo.UsuarioModificacionId = usuarioId;

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                "El equipo fue modificado o reservado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }
        return Result.Success();
    }

    private const string SoloTecnologia = "Solo Tecnología registra y modifica equipos.";

    private async Task<Result> ReferenciasValidasAsync(int tipoEquipoId, int ubicacionId, CancellationToken cancellationToken)
    {
        if (!await db.TiposEquipo.AnyAsync(x => x.TipoEquipoId == tipoEquipoId && x.Activo, cancellationToken))
            return Result.Failure("El tipo de equipo no existe o está inactivo.", ErrorType.Validation);
        if (!await db.Ubicaciones.AnyAsync(x => x.UbicacionId == ubicacionId && x.Activo, cancellationToken))
            return Result.Failure("La ubicación no existe o está inactiva.", ErrorType.Validation);
        return Result.Success();
    }

    private async Task<Result> ValidarUnicidadAsync(int equipoId, string? codigoActivo, string? numeroSerie, CancellationToken cancellationToken)
    {
        if (codigoActivo is not null && await db.Equipos.AnyAsync(x => x.EquipoId != equipoId && x.CodigoActivo == codigoActivo, cancellationToken))
            return Result.Failure("Ya existe un equipo con el código de activo indicado.", ErrorType.Conflict);
        if (numeroSerie is not null && await db.Equipos.AnyAsync(x => x.EquipoId != equipoId && x.NumeroSerie == numeroSerie, cancellationToken))
            return Result.Failure("Ya existe un equipo con el número de serie indicado.", ErrorType.Conflict);
        return Result.Success();
    }

    private static string? NormalizarOpcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
