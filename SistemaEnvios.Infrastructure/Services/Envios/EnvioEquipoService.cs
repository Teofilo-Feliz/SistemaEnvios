using FluentValidation;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Application.DTOs.Common;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Envios;

public sealed class EnvioEquipoService(
    IEnvioEquipoRepository repository,
    IUnitOfWork unitOfWork,
    IValidator<AgregarEquipoEnvioRequest> validator,
    IValidator<ActualizarEnvioEquipoRequest> actualizarValidator,
    SistemaEnviosDbContext db,
    IUserContext userContext,
    IAlcanceEnvios alcance,
    ICasoEquipoService casos,
    IValidadorTicketGlpi ticketsGlpi) : IEnvioEquipoService
{
    /// <summary>Índice único que sostiene la regla de un ticket por caso.</summary>
    private const string IndiceTicketApertura = "UX_EnvioEquipos_TicketApertura";

    public async Task<Result<int>> AgregarAsync(
        AgregarEquipoEnvioRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result<int>.Failure(validation.ToErrorMessage(), ErrorType.Validation);

        if (userContext.UserId is not Guid usuarioId)
            return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envio = await db.Envios
            .Include(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId, cancellationToken);

        if (envio is null)
            return Result<int>.Failure("El envío no existe.", ErrorType.NotFound);

        var enAlcanceEnvio = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcanceEnvio.IsFailure) return Result<int>.Failure(enAlcanceEnvio.Error!, enAlcanceEnvio.ErrorType);

        var equipo = await db.Equipos.FindAsync([request.EquipoId], cancellationToken);
        if (equipo is null)
            return Result<int>.Failure("El equipo no existe.", ErrorType.NotFound);

        if (!EsEstadoEditable(envio.EstadoEnvio.Codigo))
            return Result<int>.Failure("El envío ya fue despachado y no admite nuevos equipos.", ErrorType.Conflict);

        if (equipo.UbicacionActualId != envio.UbicacionOrigenId)
            return Result<int>.Failure(
                "El equipo no se encuentra en la ubicación de origen del envío.",
                ErrorType.Conflict);

        if (await repository.ExisteEnEnvioAsync(request.EnvioId, request.EquipoId, cancellationToken))
            return Result<int>.Failure("El equipo ya pertenece a este envío.", ErrorType.Conflict);

        var caso = await casos.BuscarAbiertoAsync(request.EquipoId, cancellationToken);
        if (caso is not null && envio.Direccion == DireccionEnvioEnum.HaciaFilial && envio.UbicacionDestinoId != caso.FilialId)
            return Result<int>.Failure(
                "El equipo tiene un caso abierto con otra filial y debe volver a ella. Descártelo de esa filial para poder reasignarlo.",
                ErrorType.Conflict);

        // Un ticket solo se estrena una vez, y solo las aperturas lo estrenan: las
        // continuaciones repiten el del caso a propósito.
        var numeroTicket = caso?.NumeroTicket ?? request.NumeroTicket.Trim();
        if (caso is null && await db.EnvioEquipos.AnyAsync(
                x => x.EnvioEquipoOrigenId == null && x.NumeroTicket == numeroTicket, cancellationToken))
            return Result<int>.Failure("El número de ticket ya fue utilizado para abrir otro caso.", ErrorType.Conflict);

        // Solo se consulta a GLPI el ticket que escribió el usuario; el heredado ya viene del caso.
        // Con la validación apagada desde Configuración no se consulta y el ticket queda marcado;
        // encendida pero sin respuesta de GLPI, entra igual y también queda marcado.
        var sinValidar = caso is null && !await ValidacionGlpi.EstaActivaAsync(db, cancellationToken);
        if (caso is null && !sinValidar)
        {
            var enGlpi = await ticketsGlpi.ValidarAsync(numeroTicket, cancellationToken);
            if (enGlpi.IsFailure) return Result<int>.Failure(enGlpi.Error!, enGlpi.ErrorType);
            sinValidar = !enGlpi.Value;
        }

        var perteneceAEnvioActivo = await db.ReservasEquipoEnvio.AnyAsync(
            x => x.EquipoId == request.EquipoId,
            cancellationToken);

        if (perteneceAEnvioActivo)
            return Result<int>.Failure("El equipo ya pertenece a otro envío activo.", ErrorType.Conflict);

        var envioEquipo = new EnvioEquipo
        {
            EnvioId = request.EnvioId,
            EquipoId = request.EquipoId,
            NumeroTicket = numeroTicket,
            EnvioEquipoOrigenId = caso?.EnvioEquipoAperturaId,
            TicketSinValidar = sinValidar,
            UsuarioSolicitanteId = usuarioId,
            Observaciones = request.Observaciones.Trim(),
            FechaCreacion = DateTime.UtcNow,
            UsuarioCreacionId = usuarioId
        };

        await repository.AgregarAsync(envioEquipo, cancellationToken);
        db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
        {
            EquipoId = request.EquipoId,
            EnvioId = request.EnvioId,
            FechaReserva = DateTime.UtcNow,
            UsuarioId = usuarioId
        });
        equipo.FechaModificacion = DateTime.UtcNow;
        equipo.UsuarioModificacionId = usuarioId;
        MarcarEnvioModificado(envio, usuarioId);
        if (sinValidar) await RevisionTicketGlpi.AvisarSinValidarAsync(db, envio, cancellationToken);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            return Result<int>.Failure(MotivoDelChoque(ex, numeroTicket), ErrorType.Conflict);
        }
        return Result<int>.Success(envioEquipo.EnvioEquipoId);
    }

    public async Task<Result<PaginaResponse<EnvioEquipoResponse>>> ListarPorEnvioAsync(
        int envioId,
        ParametrosPaginaSimple request,
        CancellationToken cancellationToken = default)
    {
        if (!await db.Envios.AnyAsync(x => x.EnvioId == envioId, cancellationToken))
            return Result<PaginaResponse<EnvioEquipoResponse>>.Failure("El envío no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<PaginaResponse<EnvioEquipoResponse>>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var pagina = await db.EnvioEquipos
            .AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .OrderBy(x => x.EnvioEquipoId)
            .PaginarAsync(request, x => new EnvioEquipoResponse(x.EnvioEquipoId, x.EnvioId, x.EquipoId, x.NumeroTicket, x.UsuarioSolicitanteId, x.Observaciones, x.EnvioEquipoOrigenId,
                db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante),
                x.TicketSinValidar,
                // Dañado al recoger (Trámite) o en el camino: la recepción lo arranca con incidencia.
                db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Dano),
                // Incompleto al recoger: qué le falta, para que la recepción lo diga.
                db.Incidencias.Where(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Incompleto)
                    .OrderByDescending(i => i.IncidenciaId).Select(i => i.Descripcion).FirstOrDefault()), cancellationToken);

        return Result<PaginaResponse<EnvioEquipoResponse>>.Success(pagina);
    }

    public async Task<Result<bool>> TicketDisponibleAsync(string numeroTicket, int? excluirEnvioEquipoId = null, CancellationToken cancellationToken = default)
    {
        var ticket = numeroTicket?.Trim();
        // Mismas reglas que al guardarlo: antes bastaba con que fueran dígitos, así que "0"
        // salía "disponible" y el front lo daba por bueno hasta que fallaba al crear el envío.
        if (!NumeroTicket.TieneFormato(ticket))
            return Result<bool>.Failure(NumeroTicket.MensajeFormato, ErrorType.Validation);
        if (!NumeroTicket.EsMayorQueCero(ticket))
            return Result<bool>.Failure(NumeroTicket.MensajeMayorQueCero, ErrorType.Validation);
        var existe = await db.EnvioEquipos.AsNoTracking().AnyAsync(
            x => x.NumeroTicket == ticket && (!excluirEnvioEquipoId.HasValue || x.EnvioEquipoId != excluirEnvioEquipoId.Value),
            cancellationToken);
        return Result<bool>.Success(!existe);
    }

    public async Task<Result> ActualizarAsync(
        ActualizarEnvioEquipoRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await actualizarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var detalle = await db.EnvioEquipos.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioEquipoId == request.EnvioEquipoId, cancellationToken);
        if (detalle is null)
            return Result.Failure("El equipo asociado al envío no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(detalle.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (!EsEstadoEditable(detalle.Envio.EstadoEnvio.Codigo))
            return Result.Failure("El envío ya fue despachado y no admite modificaciones.", ErrorType.Conflict);
        // Una continuación conserva el ticket de su caso pase lo que pase, igual que al crearla:
        // el equipo vuelve a la filial con el mismo ticket con que llegó. Solo una apertura tiene
        // un ticket propio que alguien pueda corregir.
        var esApertura = detalle.EnvioEquipoOrigenId is null;
        var ticket = esApertura ? request.NumeroTicket.Trim() : detalle.NumeroTicket;

        // Una continuación conserva el ticket de su caso, pero antes se ignoraba en silencio lo
        // que viniera en la solicitud y se devolvía éxito: el usuario corregía el ticket, veía
        // "guardado" y al recargar seguía igual, sin explicación. Mejor decirlo.
        if (!esApertura && request.NumeroTicket.Trim() != detalle.NumeroTicket)
            return Result.Failure(
                "El ticket de un equipo devuelto es el del caso que lo abrió y no se cambia aquí: " +
                "el equipo vuelve a la filial con el mismo ticket con que llegó.",
                ErrorType.Validation);

        if (esApertura)
        {
            // Solo las aperturas estrenan un ticket, así que la comparación va contra ellas.
            // Contra todas las filas, una continuación chocaría siempre con su propia apertura y
            // ni siquiera se le podrían corregir las observaciones al equipo devuelto.
            if (await db.EnvioEquipos.AnyAsync(
                    x => x.EnvioEquipoOrigenId == null && x.NumeroTicket == ticket && x.EnvioEquipoId != request.EnvioEquipoId,
                    cancellationToken))
                return Result.Failure("El número de ticket ya fue utilizado en otro envío.", ErrorType.Conflict);

            // Editar una apertura es escribir un ticket a mano igual que al crear, pero con una
            // exigencia más: el ticket tiene que ser el de ESTE equipo. Sin eso se le podía poner
            // el ticket de otra máquina y la fila quedaba mintiendo sobre a qué caso pertenece.
            //
            // Con la validación apagada desde Configuración no se consulta: un ticket nuevo queda
            // marcado "sin validar"; si no cambió, conserva la marca que ya tenía. Lo mismo cuando
            // está encendida pero GLPI no responde: dejar pasar no es validar, y antes esta rama
            // le quitaba la marca y le ponía fecha de validación sin haber consultado nada.
            var verificado = false;
            if (await ValidacionGlpi.EstaActivaAsync(db, cancellationToken))
            {
                var equipo = await db.Equipos.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.EquipoId == detalle.EquipoId, cancellationToken);
                var ticketEnGlpi = await ticketsGlpi.ValidarParaEquipoAsync(
                    ticket, equipo?.NumeroSerie, cancellationToken);
                if (ticketEnGlpi.IsFailure) return ticketEnGlpi;
                verificado = ticketEnGlpi.Value;
            }

            if (verificado)
            {
                if (detalle.TicketSinValidar)
                {
                    detalle.TicketSinValidar = false;
                    detalle.MotivoRechazoTicket = null;
                    detalle.FechaValidacionTicket = DateTime.UtcNow;
                    detalle.UsuarioValidacionTicketId = usuarioId;
                }
            }
            else if (ticket != detalle.NumeroTicket)
            {
                detalle.TicketSinValidar = true;
                detalle.MotivoRechazoTicket = null;
                await RevisionTicketGlpi.AvisarSinValidarAsync(db, detalle.Envio, cancellationToken);
            }
        }

        detalle.NumeroTicket = ticket;
        detalle.Observaciones = request.Observaciones.Trim();
        detalle.FechaModificacion = DateTime.UtcNow;
        detalle.UsuarioModificacionId = usuarioId;
        MarcarEnvioModificado(detalle.Envio, usuarioId);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("El envío fue modificado por otra operación. Actualice los datos e intente nuevamente.", ErrorType.Conflict);
        }
        return Result.Success();
    }

    public async Task<Result> QuitarAsync(int envioEquipoId, CancellationToken cancellationToken = default)
    {
        if (envioEquipoId <= 0)
            return Result.Failure("El identificador es requerido.", ErrorType.Validation);
        if (userContext.UserId is null)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var detalle = await db.EnvioEquipos.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioEquipoId == envioEquipoId, cancellationToken);
        if (detalle is null)
            return Result.Failure("El equipo asociado al envío no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(detalle.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (!EsEstadoEditable(detalle.Envio.EstadoEnvio.Codigo))
            return Result.Failure("El envío ya fue despachado y no admite modificaciones.", ErrorType.Conflict);

        var reserva = await db.ReservasEquipoEnvio.FindAsync([detalle.EquipoId], cancellationToken);
        if (reserva is not null)
            db.ReservasEquipoEnvio.Remove(reserva);
        db.EnvioEquipos.Remove(detalle);
        MarcarEnvioModificado(detalle.Envio, userContext.UserId!.Value);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("El envío fue modificado por otra operación. Actualice los datos e intente nuevamente.", ErrorType.Conflict);
        }
        return Result.Success();
    }

    /// <summary>
    /// Guarda de una vez lo que la pantalla de edición cambió en los equipos del envío.
    /// </summary>
    /// <remarks>
    /// Mismas reglas que <see cref="AgregarAsync"/>, <see cref="ActualizarAsync"/> y
    /// <see cref="QuitarAsync"/>, con tres diferencias que son la razón de existir:
    /// - todo se comprueba antes de escribir nada, y se escribe en una transacción: o se guarda
    ///   todo o nada (antes un fallo a la mitad dejaba el envío a medias);
    /// - lo que se comprueba por equipo se trae de una vez, no con consultas por equipo;
    /// - GLPI se consulta a la vez para todos los tickets, no uno detrás de otro. Corregir solo las
    ///   observaciones de un equipo ya validado no lo consulta.
    /// Las bajas se guardan primero dentro de la transacción: así un ticket o una reserva que sale
    /// puede pasar a otro equipo en la misma operación sin chocar con sus índices únicos.
    /// </remarks>
    public async Task<Result> GuardarEquiposAsync(
        int envioId, GuardarEquiposEnvioRequest request, CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (request is null)
            return Result.Failure("No se recibieron cambios de equipos.", ErrorType.Validation);

        foreach (var a in request.Agregar)
        {
            var v = await validator.ValidateAsync(new AgregarEquipoEnvioRequest
            {
                EnvioId = envioId, EquipoId = a.EquipoId, NumeroTicket = a.NumeroTicket, Observaciones = a.Observaciones
            }, cancellationToken);
            if (!v.IsValid) return Result.Failure(v.ToErrorMessage(), ErrorType.Validation);
        }
        foreach (var c in request.Actualizar)
        {
            var v = await actualizarValidator.ValidateAsync(new ActualizarEnvioEquipoRequest
            {
                EnvioEquipoId = c.EnvioEquipoId, NumeroTicket = c.NumeroTicket, Observaciones = c.Observaciones
            }, cancellationToken);
            if (!v.IsValid) return Result.Failure(v.ToErrorMessage(), ErrorType.Validation);
        }

        var envio = await db.Envios.Include(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (!EsEstadoEditable(envio.EstadoEnvio.Codigo))
            return Result.Failure("El envío ya fue despachado y no admite modificaciones.", ErrorType.Conflict);

        var filas = await db.EnvioEquipos.Where(x => x.EnvioId == envioId).ToListAsync(cancellationToken);
        var porId = filas.ToDictionary(x => x.EnvioEquipoId);

        var quitar = request.Quitar.ToHashSet();
        if (quitar.Any(id => !porId.ContainsKey(id)))
            return Result.Failure("El equipo asociado al envío no existe.", ErrorType.NotFound);

        var corregir = request.Actualizar.ToList();
        if (corregir.Any(c => !porId.ContainsKey(c.EnvioEquipoId)))
            return Result.Failure("El equipo asociado al envío no existe.", ErrorType.NotFound);
        if (corregir.GroupBy(c => c.EnvioEquipoId).Any(g => g.Count() > 1) || corregir.Any(c => quitar.Contains(c.EnvioEquipoId)))
            return Result.Failure("Un mismo equipo del envío viene más de una vez en los cambios.", ErrorType.Validation);

        // Quitar un equipo y volver a agregarlo es conservarlo con los datos nuevos: borrar la fila
        // y crear otra igual chocaría con su propia reserva.
        var agregar = new List<EquipoAAgregar>();
        foreach (var a in request.Agregar)
        {
            var quitada = filas.FirstOrDefault(f => f.EquipoId == a.EquipoId && quitar.Contains(f.EnvioEquipoId));
            if (quitada is null) { agregar.Add(a); continue; }
            quitar.Remove(quitada.EnvioEquipoId);
            corregir.Add(new EquipoACorregir
            {
                EnvioEquipoId = quitada.EnvioEquipoId, NumeroTicket = a.NumeroTicket, Observaciones = a.Observaciones
            });
        }

        // ---- Altas: todo lo de cada equipo se trae de una vez.
        if (agregar.GroupBy(a => a.EquipoId).Any(g => g.Count() > 1))
            return Result.Failure("El equipo ya pertenece a este envío.", ErrorType.Conflict);
        var idsAgregar = agregar.Select(a => a.EquipoId).ToArray();
        var equipos = await db.Equipos.Where(x => idsAgregar.Contains(x.EquipoId))
            .ToDictionaryAsync(x => x.EquipoId, cancellationToken);
        var casosDe = await casos.BuscarAbiertosAsync(idsAgregar, cancellationToken);
        var reservados = (await db.ReservasEquipoEnvio.AsNoTracking()
                .Where(r => idsAgregar.Contains(r.EquipoId))
                .Select(r => r.EquipoId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var quedan = filas.Where(f => !quitar.Contains(f.EnvioEquipoId)).ToList();

        var altas = new List<(EquipoAAgregar Pedido, Equipo Equipo, CasoAbiertoResponse? Caso, string Ticket)>();
        foreach (var a in agregar)
        {
            if (!equipos.TryGetValue(a.EquipoId, out var equipo))
                return Result.Failure("El equipo no existe.", ErrorType.NotFound);
            if (equipo.UbicacionActualId != envio.UbicacionOrigenId)
                return Result.Failure("El equipo no se encuentra en la ubicación de origen del envío.", ErrorType.Conflict);
            if (quedan.Any(f => f.EquipoId == a.EquipoId))
                return Result.Failure("El equipo ya pertenece a este envío.", ErrorType.Conflict);
            var caso = casosDe[a.EquipoId];
            if (caso is not null && envio.Direccion == DireccionEnvioEnum.HaciaFilial && envio.UbicacionDestinoId != caso.FilialId)
                return Result.Failure(
                    "El equipo tiene un caso abierto con otra filial y debe volver a ella. Descártelo de esa filial para poder reasignarlo.",
                    ErrorType.Conflict);
            if (reservados.Contains(a.EquipoId))
                return Result.Failure("El equipo ya pertenece a otro envío activo.", ErrorType.Conflict);
            altas.Add((a, equipo, caso, caso?.NumeroTicket ?? a.NumeroTicket.Trim()));
        }

        // ---- Correcciones: una continuación conserva el ticket de su caso (ver ActualizarAsync).
        var cambios = new List<(EquipoACorregir Pedido, EnvioEquipo Fila, string Ticket)>();
        foreach (var c in corregir)
        {
            var fila = porId[c.EnvioEquipoId];
            var esApertura = fila.EnvioEquipoOrigenId is null;
            if (!esApertura && c.NumeroTicket.Trim() != fila.NumeroTicket)
                return Result.Failure(
                    "El ticket de un equipo devuelto es el del caso que lo abrió y no se cambia aquí: " +
                    "el equipo vuelve a la filial con el mismo ticket con que llegó.",
                    ErrorType.Validation);
            cambios.Add((c, fila, esApertura ? c.NumeroTicket.Trim() : fila.NumeroTicket));
        }

        // ---- Un ticket solo lo estrena una apertura. Las filas que salen o cambian de ticket en
        // esta misma operación no cuentan: su ticket queda libre.
        var estrenos = altas.Where(x => x.Caso is null).Select(x => x.Ticket)
            .Concat(cambios.Where(x => x.Fila.EnvioEquipoOrigenId is null).Select(x => x.Ticket))
            .ToList();
        var repetido = estrenos.GroupBy(x => x, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
            return Result.Failure($"El ticket {repetido.Key} está repetido en el envío.", ErrorType.Conflict);
        var liberadas = quitar.Concat(cambios.Select(x => x.Fila.EnvioEquipoId)).ToArray();
        var usado = estrenos.Count == 0 ? null : await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EnvioEquipoOrigenId == null && estrenos.Contains(x.NumeroTicket) && !liberadas.Contains(x.EnvioEquipoId))
            .Select(x => x.NumeroTicket)
            .FirstOrDefaultAsync(cancellationToken);
        if (usado is not null)
            return Result.Failure($"El ticket {usado} ya fue utilizado para abrir otro caso.", ErrorType.Conflict);

        // ---- GLPI, todos a la vez. Apagada desde Configuración no se consulta: lo nuevo entra
        // "sin validar". Encendida pero sin respuesta, entra igual y también queda marcado.
        var glpiActiva = await ValidacionGlpi.EstaActivaAsync(db, cancellationToken);
        var serialDe = cambios.Count == 0 ? [] : await db.Equipos.AsNoTracking()
            .Where(x => cambios.Select(c => c.Fila.EquipoId).Contains(x.EquipoId))
            .ToDictionaryAsync(x => x.EquipoId, x => x.NumeroSerie, cancellationToken);
        var consultasAltas = altas.Select(x => x.Caso is null && glpiActiva
            ? ticketsGlpi.ValidarAsync(x.Ticket, cancellationToken)
            : null).ToArray();
        // Una corrección se consulta si el ticket cambió o si seguía sin validar: con el mismo ticket
        // ya validado no hay nada nuevo que preguntar.
        var consultasCambios = cambios.Select(x => x.Fila.EnvioEquipoOrigenId is null && glpiActiva
                && (x.Ticket != x.Fila.NumeroTicket || x.Fila.TicketSinValidar)
            ? ticketsGlpi.ValidarParaEquipoAsync(x.Ticket, serialDe.GetValueOrDefault(x.Fila.EquipoId), cancellationToken)
            : null).ToArray();
        await Task.WhenAll(consultasAltas.Concat(consultasCambios).OfType<Task<Result<bool>>>());
        var rechazo = consultasAltas.Concat(consultasCambios).OfType<Task<Result<bool>>>()
            .Select(t => t.Result).FirstOrDefault(r => r.IsFailure);
        if (rechazo is not null) return Result.Failure(rechazo.Error!, rechazo.ErrorType);

        // ---- Escribir: bajas primero, luego altas y correcciones; todo o nada.
        var ahora = DateTime.UtcNow;
        var haySinValidar = false;
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                if (quitar.Count > 0)
                {
                    var equiposQueSalen = quitar.Select(id => porId[id].EquipoId).ToArray();
                    db.ReservasEquipoEnvio.RemoveRange(await db.ReservasEquipoEnvio
                        .Where(r => equiposQueSalen.Contains(r.EquipoId)).ToListAsync(cancellationToken));
                    db.EnvioEquipos.RemoveRange(quitar.Select(id => porId[id]));
                    MarcarEnvioModificado(envio, usuarioId);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                for (var i = 0; i < altas.Count; i++)
                {
                    var (pedido, equipo, caso, ticket) = altas[i];
                    var sinValidar = caso is null && (consultasAltas[i] is null || !consultasAltas[i]!.Result.Value);
                    haySinValidar |= sinValidar;
                    db.EnvioEquipos.Add(new EnvioEquipo
                    {
                        EnvioId = envioId,
                        EquipoId = pedido.EquipoId,
                        NumeroTicket = ticket,
                        EnvioEquipoOrigenId = caso?.EnvioEquipoAperturaId,
                        TicketSinValidar = sinValidar,
                        UsuarioSolicitanteId = usuarioId,
                        Observaciones = pedido.Observaciones.Trim(),
                        FechaCreacion = ahora,
                        UsuarioCreacionId = usuarioId
                    });
                    db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
                    {
                        EquipoId = pedido.EquipoId, EnvioId = envioId, FechaReserva = ahora, UsuarioId = usuarioId
                    });
                    equipo.FechaModificacion = ahora;
                    equipo.UsuarioModificacionId = usuarioId;
                }

                for (var i = 0; i < cambios.Count; i++)
                {
                    var (pedido, fila, ticket) = cambios[i];
                    if (fila.EnvioEquipoOrigenId is null)
                    {
                        var verificado = consultasCambios[i] is { } consulta && consulta.Result.Value;
                        if (verificado && fila.TicketSinValidar)
                        {
                            fila.TicketSinValidar = false;
                            fila.MotivoRechazoTicket = null;
                            fila.FechaValidacionTicket = ahora;
                            fila.UsuarioValidacionTicketId = usuarioId;
                        }
                        else if (!verificado && ticket != fila.NumeroTicket)
                        {
                            fila.TicketSinValidar = true;
                            fila.MotivoRechazoTicket = null;
                            haySinValidar = true;
                        }
                    }
                    fila.NumeroTicket = ticket;
                    fila.Observaciones = pedido.Observaciones.Trim();
                    fila.FechaModificacion = ahora;
                    fila.UsuarioModificacionId = usuarioId;
                }

                if (haySinValidar) await RevisionTicketGlpi.AvisarSinValidarAsync(db, envio, cancellationToken);
                MarcarEnvioModificado(envio, usuarioId);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("El envío fue modificado por otra operación. Actualice los datos e intente nuevamente.", ErrorType.Conflict);
        }
        catch (DbUpdateException ex)
        {
            return Result.Failure(MotivoDelChoque(ex, string.Join(", ", estrenos)), ErrorType.Conflict);
        }
        return Result.Success();
    }

    /// <summary>
    /// Dice cuál de las dos reglas se rompió en la carrera entre dos peticiones.
    /// </summary>
    /// <remarks>
    /// Aquí pueden reventar dos índices únicos distintos: PK_ReservasEquipoEnvio, cuando otro
    /// envío se llevó el equipo, y UX_EnvioEquipos_TicketApertura, cuando otro caso se quedó con
    /// el ticket. Antes los dos salían como "el equipo fue reservado por otro envío", así que
    /// quien chocaba por el ticket se iba a buscar el problema al sitio equivocado.
    ///
    /// Se mira el nombre del índice en el mensaje de SQL Server en vez del número de error: 2601
    /// y 2627 dicen que hubo duplicado, pero no cuál.
    /// </remarks>
    private static string MotivoDelChoque(DbUpdateException ex, string numeroTicket)
    {
        var detalle = ex.InnerException?.Message ?? ex.Message;

        if (detalle.Contains(IndiceTicketApertura, StringComparison.OrdinalIgnoreCase))
        {
            return $"El ticket {numeroTicket} fue utilizado para abrir otro caso mientras se " +
                   "procesaba la solicitud. Un ticket solo puede abrir un caso.";
        }

        return "El equipo fue reservado por otro envío mientras se procesaba la solicitud.";
    }

    // Igual que en EnvioService: los equipos se pueden tocar mientras el envío no se mueva.
    private static bool EsEstadoEditable(string codigo) =>
        codigo is EstadoEnvioCodigos.EnFilial or EstadoEnvioCodigos.EnPreparacionTecnologia;

    private static void MarcarEnvioModificado(Envio envio, Guid usuarioId)
    {
        envio.FechaModificacion = DateTime.UtcNow;
        envio.UsuarioModificacionId = usuarioId;
    }
}
