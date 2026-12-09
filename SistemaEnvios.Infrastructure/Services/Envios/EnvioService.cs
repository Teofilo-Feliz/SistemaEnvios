using FluentValidation;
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
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Equipos;

namespace SistemaEnvios.Infrastructure.Services.Envios;

public sealed class EnvioService(
    IGenericRepository<Envio> envios,
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IValidator<CrearEnvioRequest> validator,
    IValidator<ActualizarEnvioRequest> actualizarValidator,
    IUserContext userContext,
    IAlcanceEnvios alcance,
    ICasoEquipoService casos,
    IValidadorTicketGlpi ticketsGlpi,
    SemaforoEtapaService semaforos) : IEnvioService
{
    public async Task<Result<EnvioResponse>> CrearConEquiposAsync(CrearEnvioConEquiposRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Equipos is null || request.Equipos.Count == 0)
            return Result<EnvioResponse>.Failure("El envío debe incluir al menos un equipo.", ErrorType.Validation);
        // Los equipos que arrastran un caso abierto heredan su ticket, así que lo que venga
        // en la solicitud para ellos no se valida ni se usa: el ticket es del caso, no del viaje.
        //
        // Todo lo que se comprueba por equipo se trae de una vez: antes eran unas cinco consultas
        // por equipo, en serie, y con la base en otra máquina un envío de diez equipos pasaba de
        // cincuenta idas y vueltas. Ahora son un número fijo, tenga los equipos que tenga.
        var equipoIds = request.Equipos.Select(x => x.EquipoId).Distinct().ToArray();
        var casosPorEquipo = await casos.BuscarAbiertosAsync(equipoIds, cancellationToken);

        var ticketsNuevos = request.Equipos
            .Where(x => casosPorEquipo[x.EquipoId] is null)
            .Select(x => x.NumeroTicket?.Trim())
            .ToList();
        if (ticketsNuevos.Any(x => !NumeroTicket.EsValido(x)) ||
            ticketsNuevos.Distinct(StringComparer.Ordinal).Count() != ticketsNuevos.Count)
            return Result<EnvioResponse>.Failure(
                "Los tickets deben ser numéricos, mayores que cero, de 3 a 50 dígitos y no repetirse.",
                ErrorType.Validation);

        // Se comprueban todos contra GLPI antes de tocar la base: si uno no existe, el envío no
        // llega a crearse a medias. Solo los nuevos; los heredados de un caso ya están fuera de
        // esta lista por construcción. En paralelo y con tope: en serie, tres tickets con GLPI
        // lento pasaban del minuto y el navegador abandonaba antes.
        //
        // Con la validación apagada desde Configuración (GLPI caído) no se consulta: los tickets
        // nuevos entran marcados como "sin validar" para revalidarlos cuando GLPI vuelva.
        //
        // Encendida pero sin respuesta de GLPI pasa lo mismo ticket a ticket: entran, pero marcados.
        var glpiActiva = await ValidacionGlpi.EstaActivaAsync(db, cancellationToken);
        IReadOnlySet<string> sinVerificar = new HashSet<string>();
        if (glpiActiva)
        {
            var enGlpi = await ticketsGlpi.ValidarVariosAsync([.. ticketsNuevos!], cancellationToken);
            if (enGlpi.IsFailure)
                return Result<EnvioResponse>.Failure(enGlpi.Error!, enGlpi.ErrorType);
            sinVerificar = enGlpi.Value!;
        }
        if (userContext.UserId is not Guid usuarioId)
            return Result<EnvioResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        // Todo se arma en memoria y se guarda con un único SaveChanges, que ya es atómico.
        // Antes eran dos: el envío se guardaba primero y los equipos después, así que un fallo
        // en el segundo paso dejaba un envío vacío, y un reintento por error transitorio de SQL
        // volvía a ejecutar la creación sobre un contexto que aún seguía a la entidad anterior,
        // duplicando el envío.
        var envioResult = await ConstruirEnvioAsync(
            new CrearEnvioRequest
            {
                UbicacionOrigenId = request.UbicacionOrigenId,
                UbicacionDestinoId = request.UbicacionDestinoId,
                Observaciones = request.Observaciones,
            },
            usuarioId, cancellationToken);
        if (envioResult.IsFailure)
            return Result<EnvioResponse>.Failure(envioResult.Error!, envioResult.ErrorType);

        var envio = envioResult.Value!;
        var fechaAsociacion = DateTime.UtcNow;

        // Sin seguimiento: lo que dice la base ahora, no una copia que el contexto ya tuviera.
        // Asignar a filial fija la filial asignada y guarda (en su transacción) justo antes de llamar aquí.
        var equipoDe = await db.Equipos.AsNoTracking()
            .Include(x => x.UbicacionAsignada)
            .Where(x => equipoIds.Contains(x.EquipoId))
            .ToDictionaryAsync(x => x.EquipoId, cancellationToken);
        var reservados = (await db.ReservasEquipoEnvio.AsNoTracking()
                .Where(x => equipoIds.Contains(x.EquipoId))
                .Select(x => x.EquipoId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var ticketsAEstrenar = request.Equipos
            .Where(x => casosPorEquipo[x.EquipoId] is null)
            .Select(x => x.NumeroTicket.Trim())
            .Distinct()
            .ToArray();
        // Un ticket solo puede estrenarse una vez: se compara contra las aperturas, que son las
        // únicas filas que lo estrenan. Las continuaciones repiten el ticket a propósito.
        var ticketsUsados = ticketsAEstrenar.Length == 0
            ? []
            : (await db.EnvioEquipos.AsNoTracking()
                    .Where(x => x.EnvioEquipoOrigenId == null && ticketsAEstrenar.Contains(x.NumeroTicket))
                    .Select(x => x.NumeroTicket)
                    .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

        foreach (var item in request.Equipos)
        {
            if (!equipoDe.TryGetValue(item.EquipoId, out var equipo) || equipo.UbicacionActualId != request.UbicacionOrigenId)
                return Result<EnvioResponse>.Failure("Uno de los equipos no existe o no está en el origen.", ErrorType.Conflict);
            // Descartado, de otra filial o (desde Tecnología) no asignado al destino: no va.
            var asignacion = ReglaAsignacion.Validar(equipo, envio);
            if (asignacion.IsFailure)
                return Result<EnvioResponse>.Failure(asignacion.Error!, asignacion.ErrorType);
            if (reservados.Contains(item.EquipoId))
                return Result<EnvioResponse>.Failure($"El equipo ya pertenece a otro envío activo.", ErrorType.Conflict);

            var caso = casosPorEquipo[item.EquipoId];

            var ticket = caso?.NumeroTicket ?? item.NumeroTicket.Trim();
            if (caso is null && ticketsUsados.Contains(ticket))
                return Result<EnvioResponse>.Failure($"El ticket {ticket} ya fue utilizado para abrir otro caso.", ErrorType.Conflict);

            db.EnvioEquipos.Add(new EnvioEquipo
            {
                Envio = envio,
                EquipoId = item.EquipoId,
                NumeroTicket = ticket,
                EnvioEquipoOrigenId = caso?.EnvioEquipoAperturaId,
                // El heredado de un caso ya se validó al abrirlo; solo el nuevo puede entrar sin validar.
                TicketSinValidar = caso is null && (!glpiActiva || sinVerificar.Contains(ticket)),
                Observaciones = item.Observaciones?.Trim() ?? "Equipo asociado al envío.",
                UsuarioSolicitanteId = usuarioId,
                FechaCreacion = fechaAsociacion,
                UsuarioCreacionId = usuarioId,
            });
            db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
            {
                EquipoId = item.EquipoId,
                Envio = envio,
                FechaReserva = fechaAsociacion,
                UsuarioId = usuarioId,
            });
        }

        if (db.EnvioEquipos.Local.Any(x => x.Envio == envio && x.TicketSinValidar))
            await RevisionTicketGlpi.AvisarSinValidarAsync(db, envio, cancellationToken);

        var aperturas = casosPorEquipo.Values
            .Where(x => x is not null)
            .Select(x => x!.EnvioEquipoAperturaId)
            .ToArray();
        if (aperturas.Length > 0 && await db.EnvioEquipos.AsNoTracking()
                .AnyAsync(x => aperturas.Contains(x.EnvioEquipoId) && x.FechaCierreCaso != null, cancellationToken))
        {
            return Result<EnvioResponse>.Failure(
                "El caso de uno de los equipos se cerró mientras se preparaba el envío. " +
                "Vuelva a cargar la pantalla antes de intentarlo de nuevo.",
                ErrorType.Conflict);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return await ExplicarConflictoAsync(request, casosPorEquipo, cancellationToken);
        }
        return Result<EnvioResponse>.Success(ToResponse(envio));
    }
    /// <summary>
    /// Qué chocó exactamente, para que el mensaje lo diga.
    /// </summary>
    /// <remarks>
    /// Se vuelve a preguntar a la base en vez de leer el texto del error de SQL Server: ahí el
    /// nombre del índice se rompe con cualquier renombrado y el valor duplicado hay que
    /// trocearlo de una frase.
    ///
    /// Medido en la prueba de concurrencia: con ocho personas usando el mismo ticket, a las siete
    /// que pierden las para el índice, no la comprobación previa. O sea, este es el camino normal
    /// cuando dos personas coinciden, no un caso raro.
    /// </remarks>
    private async Task<Result<EnvioResponse>> ExplicarConflictoAsync(
        CrearEnvioConEquiposRequest request,
        IReadOnlyDictionary<int, CasoAbiertoResponse?> casosPorEquipo,
        CancellationToken cancellationToken)
    {
        var ticketsNuevos = request.Equipos
            .Where(x => casosPorEquipo[x.EquipoId] is null)
            .Select(x => x.NumeroTicket.Trim())
            .ToArray();

        var tomado = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EnvioEquipoOrigenId == null && ticketsNuevos.Contains(x.NumeroTicket))
            .Select(x => x.NumeroTicket)
            .FirstOrDefaultAsync(cancellationToken);
        if (tomado is not null)
        {
            return Result<EnvioResponse>.Failure(
                $"El ticket {tomado} ya fue utilizado para abrir otro caso. " +
                "Alguien lo registró mientras usted llenaba el formulario.",
                ErrorType.Conflict);
        }

        var equipoIds = request.Equipos.Select(x => x.EquipoId).ToArray();
        var reservado = await db.ReservasEquipoEnvio.AsNoTracking()
            .Where(x => equipoIds.Contains(x.EquipoId))
            .Select(x => x.Equipo.NumeroSerie ?? x.Equipo.CodigoActivo)
            .FirstOrDefaultAsync(cancellationToken);
        if (reservado is not null)
        {
            return Result<EnvioResponse>.Failure(
                $"El equipo {reservado} ya viaja en otro envío activo. " +
                "Alguien lo agregó mientras usted llenaba el formulario.",
                ErrorType.Conflict);
        }

        return Result<EnvioResponse>.Failure(
            "No fue posible asociar los equipos; el envío no se creó.", ErrorType.Conflict);
    }

    public async Task<Result<EnvioResponse>> CrearAsync(
        CrearEnvioRequest request,
        CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId)
            return Result<EnvioResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var construido = await ConstruirEnvioAsync(request, usuarioId, cancellationToken);
        if (construido.IsFailure)
            return Result<EnvioResponse>.Failure(construido.Error!, construido.ErrorType);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<EnvioResponse>.Success(ToResponse(construido.Value!));
    }

    /// <summary>
    /// Deja el envío y su primer registro de historial en el contexto, sin guardar. Quien llama
    /// decide cuándo persistir, para que crear un envío con equipos sea un solo SaveChanges.
    /// </summary>
    private async Task<Result<Envio>> ConstruirEnvioAsync(
        CrearEnvioRequest request,
        Guid usuarioId,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result<Envio>.Failure(validation.ToErrorMessage(), ErrorType.Validation);

        var ubicaciones = await db.Ubicaciones
            .Where(x => (x.UbicacionId == request.UbicacionOrigenId ||
                         x.UbicacionId == request.UbicacionDestinoId) && x.Activo)
            .ToDictionaryAsync(x => x.UbicacionId, cancellationToken);

        if (ubicaciones.Count != 2)
            return Result<Envio>.Failure("La ubicación de origen o destino no existe o está inactiva.", ErrorType.Validation);

        var origen = ubicaciones[request.UbicacionOrigenId];
        var destino = ubicaciones[request.UbicacionDestinoId];
        var direccionResult = DeterminarDireccion(origen, destino);

        if (direccionResult.IsFailure)
            return Result<Envio>.Failure(direccionResult.Error!, direccionResult.ErrorType);

        var direccion = direccionResult.Value;

        // Un usuario de filial solo crea envíos de su propia filial. Sin esto podría registrar
        // uno a nombre de otra y después ni verlo, porque el alcance de lectura sí filtra.
        if (await alcance.ResolverPerfilAsync(cancellationToken) == PerfilAlcance.Filial)
        {
            var filialDelEnvio = direccion == DireccionEnvioEnum.HaciaTecnologia ? origen : destino;
            if (filialDelEnvio.FilialExternaId != userContext.AffiliateId)
                return Result<Envio>.Failure(
                    $"Solo puede registrar envíos de su filial ({filialDelEnvio.Nombre} no le corresponde).",
                    ErrorType.Forbidden);
        }

        var codigoInicial = direccion == DireccionEnvioEnum.HaciaTecnologia
            ? EstadoEnvioCodigos.EnFilial
            : EstadoEnvioCodigos.EnPreparacionTecnologia;
        var estadoInicial = await db.EstadosEnvio.FirstOrDefaultAsync(
            x => x.Codigo == codigoInicial && x.Activo,
            cancellationToken);

        if (estadoInicial is null)
            return Result<Envio>.Failure("El estado inicial del flujo no se encuentra configurado.", ErrorType.Conflict);

        // Ni NumeroEnvio ni FechaCreacion se asignan aquí: los pone la base al insertar, el
        // primero calculado a partir del segundo. EF los lee de vuelta tras el SaveChanges.
        var fechaActual = DateTime.UtcNow;
        var envio = new Envio
        {
            UbicacionOrigenId = request.UbicacionOrigenId,
            UbicacionDestinoId = request.UbicacionDestinoId,
            EstadoEnvioId = estadoInicial.EstadoEnvioId,
            Direccion = direccion,
            UsuarioSolicitanteId = usuarioId,
            Observaciones = NormalizarOpcional(request.Observaciones),
            UsuarioCreacionId = usuarioId
        };

        await envios.AddAsync(envio, cancellationToken);
        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            Envio = envio,
            EstadoEnvioId = estadoInicial.EstadoEnvioId,
            UbicacionId = request.UbicacionOrigenId,
            UsuarioId = usuarioId,
            Fecha = fechaActual,
            Observaciones = "Envío creado.",
            FechaCreacion = fechaActual,
            UsuarioCreacionId = usuarioId
        });

        return Result<Envio>.Success(envio);
    }

    public async Task<Result<EnvioResponse>> ObtenerAsync(
        int envioId,
        CancellationToken cancellationToken = default)
    {
        var envio = await db.Envios.Include(x => x.UbicacionOrigen).Include(x => x.UbicacionDestino).Include(x => x.Transporte!).ThenInclude(x => x.TipoTransporte).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (envio is null)
            return Result<EnvioResponse>.Failure("El envío no existe.", ErrorType.NotFound);

        var permitido = await alcance.VerificarAsync(envioId, cancellationToken);
        if (permitido.IsFailure)
            return Result<EnvioResponse>.Failure(permitido.Error!, permitido.ErrorType);

        var choferACargo = await db.AsignacionesChofer.AnyAsync(x => x.EnvioId == envioId && x.Activa, cancellationToken);
        // Solo en el detalle: una consulta por envío no cabe en la lista. El traslado se cierra
        // cuando Tecnología completa la recepción, pero el estado también se mira para no mostrar
        // a Trámite como responsable si el envío ya salió de sus manos por otra vía.
        var responsableTramite = await db.TrasladosTramite
            .Where(x => x.EnvioId == envioId && x.Activo
                && (x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.RecibidoPorTramiteArchivo
                    || x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATecnologia))
            .Select(x => x.NombreUsuario)
            .FirstOrDefaultAsync(cancellationToken);
        var respuesta = ToResponse(envio) with
        {
            ChoferACargo = choferACargo,
            ResponsableTramite = responsableTramite
        };
        return Result<EnvioResponse>.Success((await ConSemaforoAsync([respuesta], cancellationToken)).Single());
    }

    public async Task<Result<PaginaResponse<EnvioResponse>>> ConsultarAsync(ConsultarEnviosRequest request, CancellationToken cancellationToken = default)
    {
        var mapeada = await alcance.VerificarFilialMapeadaAsync(cancellationToken);
        if (mapeada.IsFailure)
            return Result<PaginaResponse<EnvioResponse>>.Failure(mapeada.Error!, mapeada.ErrorType);

        var filtro = FiltroAvanzadoEnvios.Construir(request.Filtro);
        if (filtro.IsFailure)
            return Result<PaginaResponse<EnvioResponse>>.Failure(filtro.Error!, filtro.ErrorType);

        var query = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken);
        if (filtro.Value is { } condicion) query = query.Where(condicion);
        if (!string.IsNullOrWhiteSpace(request.Search)) { var term = request.Search.Trim(); query = query.Where(x => x.NumeroEnvio.Contains(term) || (x.Observaciones != null && x.Observaciones.Contains(term))); }
        if (request.EstadoEnvioId.HasValue) query = query.Where(x => x.EstadoEnvioId == request.EstadoEnvioId);
        if (request.TipoTransporteId.HasValue) query = query.Where(x => x.Transporte != null && x.Transporte.TipoTransporteId == request.TipoTransporteId);
        if (request.UbicacionOrigenId.HasValue) query = query.Where(x => x.UbicacionOrigenId == request.UbicacionOrigenId);
        if (request.UbicacionDestinoId.HasValue) query = query.Where(x => x.UbicacionDestinoId == request.UbicacionDestinoId);
        if (request.UbicacionId.HasValue) query = query.Where(x => x.UbicacionOrigenId == request.UbicacionId || x.UbicacionDestinoId == request.UbicacionId);
        if (request.Direccion is 1 or 2) query = query.Where(x => (int)x.Direccion == request.Direccion);
        if (request.EstadoCodigos is { Length: > 0 } codigos) query = query.Where(x => codigos.Contains(x.EstadoEnvio.Codigo));
        if (request.EstrategiaTransporte is { } estrategia) query = query.Where(x => x.Transporte != null && x.Transporte.TipoTransporte.Estrategia == estrategia);
        // Deja pasar los que aún no tienen transporte: el envío que Tecnología despacha espera a
        // que Transportación le asigne chofer, y hasta entonces no hay transporte que consultar.
        if (request.ExcluirEstrategiaTransporte is { } excluida) query = query.Where(x => x.Transporte == null || x.Transporte.TipoTransporte.Estrategia != excluida);
        // En SQL, para que el paginador y el total cuenten solo los atrasados.
        if (request.SoloAtrasados) query = query.Where(await semaforos.FiltroAtrasadosAsync(cancellationToken));
        var pagina = await query.OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.EnvioId)
            .PaginarAsync(request, x => new EnvioResponse(x.EnvioId,x.NumeroEnvio,x.UbicacionOrigenId,x.UbicacionDestinoId,x.EstadoEnvioId,x.Direccion,x.UsuarioSolicitanteId,x.Observaciones,x.Transporte == null ? null : x.Transporte.TipoTransporteId,x.Transporte == null ? null : x.Transporte.TipoTransporte.Estrategia,x.Transporte == null ? null : x.Transporte.TipoTransporte.Nombre,
                // Devuelto por el chofer: su última entrega fue rechazada y sigue sin volver a entregarse.
                // Mientras siga de vuelta en el estado desde el que se entregó; si siguió por otro camino, ya no lo está.
                x.AsignacionesChofer.OrderByDescending(a => a.AsignacionChoferId)
                    .Select(a => a.Resultado == ResultadoAsignacionChoferEnum.Rechazada && a.EstadoOrigenId == x.EstadoEnvioId)
                    .FirstOrDefault()
                    // Si otro chofer lo sigue teniendo (un cambio en ruta que el nuevo no aceptó), no volvió a nadie.
                    && !x.AsignacionesChofer.Any(a => a.Activa),
                x.AsignacionesChofer.Any(a => a.Activa),
                // ResponsableTramite: solo el detalle lo trae.
                null), cancellationToken);
        return Result<PaginaResponse<EnvioResponse>>.Success(
            pagina with { Items = await ConSemaforoAsync(pagina.Items, cancellationToken) });
    }

    /// <summary>
    /// Agrega a cada envío su semáforo y sus horas en la etapa: una consulta aparte con los ids de
    /// la página. Los de un estado final quedan sin nada.
    /// </summary>
    private async Task<IReadOnlyCollection<EnvioResponse>> ConSemaforoAsync(
        IReadOnlyCollection<EnvioResponse> items, CancellationToken cancellationToken)
    {
        var medidas = await semaforos.MedirAsync(items.Select(x => x.EnvioId), cancellationToken);
        if (medidas.Count == 0) return items;
        return [.. items.Select(x => medidas.TryGetValue(x.EnvioId, out var m)
            ? x with { Semaforo = m.Semaforo, HorasEnEtapa = m.Horas }
            : x)];
    }

    public async Task<Result> ActualizarAsync(
        ActualizarEnvioRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await actualizarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envio = await db.Envios.Include(x => x.EstadoEnvio).Include(x => x.UbicacionOrigen)
            .FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId, cancellationToken);
        if (envio is null)
            return Result.Failure("El envío no existe.", ErrorType.NotFound);

        // Sin esto se podía editar cualquier envío conociendo su id, incluso de otra filial.
        var enAlcance = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;

        if (!EsEstadoEditable(envio.EstadoEnvio.Codigo))
            return Result.Failure("El envío ya fue despachado y no admite modificaciones.", ErrorType.Conflict);

        var custodia = await VerificarCustodiaAsync(envio, cancellationToken);
        if (custodia.IsFailure) return custodia;

        // Se traen también las ubicaciones actuales del envío: sin ellas el historial diría
        // "Origen: #4 → Azua" en vez de nombrar de dónde venía.
        int[] involucradas = [
            request.UbicacionOrigenId, request.UbicacionDestinoId,
            envio.UbicacionOrigenId, envio.UbicacionDestinoId];
        var ubicaciones = await db.Ubicaciones
            .Where(x => involucradas.Contains(x.UbicacionId))
            .ToDictionaryAsync(x => x.UbicacionId, cancellationToken);

        if (!ubicaciones.TryGetValue(request.UbicacionOrigenId, out var nuevoOrigen) || !nuevoOrigen.Activo ||
            !ubicaciones.TryGetValue(request.UbicacionDestinoId, out var nuevoDestino) || !nuevoDestino.Activo)
            return Result.Failure("La ubicación de origen o destino no existe o está inactiva.", ErrorType.Validation);

        var direccionResult = DeterminarDireccion(nuevoOrigen, nuevoDestino);
        if (direccionResult.IsFailure)
            return Result.Failure(direccionResult.Error!, direccionResult.ErrorType);

        var codigoInicial = direccionResult.Value == DireccionEnvioEnum.HaciaTecnologia
            ? EstadoEnvioCodigos.EnFilial
            : EstadoEnvioCodigos.EnPreparacionTecnologia;
        var estadoInicial = await db.EstadosEnvio.FirstOrDefaultAsync(
            x => x.Codigo == codigoInicial && x.Activo,
            cancellationToken);
        if (estadoInicial is null)
            return Result.Failure("El estado inicial del flujo no se encuentra configurado.", ErrorType.Conflict);

        var equiposFueraDelNuevoOrigen = await db.EnvioEquipos
            .AnyAsync(
                x => x.EnvioId == envio.EnvioId &&
                     x.Equipo.UbicacionActualId != request.UbicacionOrigenId,
                cancellationToken);
        if (equiposFueraDelNuevoOrigen)
            return Result.Failure(
                "No se puede cambiar el origen porque uno o más equipos no se encuentran en la nueva ubicación.",
                ErrorType.Conflict);

        // Con otro origen u otro destino, cada equipo del envío tiene que seguir cumpliendo la regla
        // de asignación: si no, cambiar el destino mandaría a una filial equipos que no son suyos.
        if (request.UbicacionOrigenId != envio.UbicacionOrigenId || request.UbicacionDestinoId != envio.UbicacionDestinoId)
        {
            var editado = new Envio
            {
                EnvioId = envio.EnvioId,
                UbicacionOrigenId = request.UbicacionOrigenId,
                UbicacionDestinoId = request.UbicacionDestinoId,
                Direccion = direccionResult.Value,
            };
            var equiposDelEnvio = await db.Equipos.AsNoTracking()
                .Include(x => x.UbicacionAsignada)
                .Where(x => db.EnvioEquipos.Any(e => e.EnvioId == envio.EnvioId && e.EquipoId == x.EquipoId))
                .OrderBy(x => x.EquipoId)
                .ToListAsync(cancellationToken);
            foreach (var equipo in equiposDelEnvio)
            {
                var asignacion = ReglaAsignacion.Validar(equipo, editado);
                if (asignacion.IsFailure) return asignacion;
            }
        }

        var fecha = DateTime.UtcNow;
        var observacionesNuevas = NormalizarOpcional(request.Observaciones);
        // El detalle del cambio se arma antes de mutar el envío: después ya no hay con qué
        // comparar, y un historial que solo diga "se editó" no sirve para auditar nada.
        var cambios = DescribirCambios(envio, request, observacionesNuevas, ubicaciones);

        envio.UbicacionOrigenId = request.UbicacionOrigenId;
        envio.UbicacionDestinoId = request.UbicacionDestinoId;
        envio.Direccion = direccionResult.Value;
        envio.EstadoEnvioId = estadoInicial.EstadoEnvioId;
        envio.Observaciones = observacionesNuevas;
        envio.FechaModificacion = fecha;
        envio.UsuarioModificacionId = usuarioId;

        if (cambios.Count > 0)
        {
            db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
            {
                EnvioId = envio.EnvioId,
                EstadoEnvioId = estadoInicial.EstadoEnvioId,
                UbicacionId = envio.UbicacionOrigenId,
                UsuarioId = usuarioId,
                Fecha = fecha,
                Observaciones = $"Envío editado. {string.Join(" ", cambios)}",
                FechaCreacion = fecha,
                UsuarioCreacionId = usuarioId
            });
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                "El envío fue modificado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }
        return Result.Success();
    }

    private static Result<DireccionEnvioEnum> DeterminarDireccion(Ubicacion origen, Ubicacion destino)
    {
        if (origen.Tipo == TipoUbicacionEnum.Filial && destino.Tipo == TipoUbicacionEnum.Tecnologia)
            return Result<DireccionEnvioEnum>.Success(DireccionEnvioEnum.HaciaTecnologia);

        if (origen.Tipo == TipoUbicacionEnum.Tecnologia && destino.Tipo == TipoUbicacionEnum.Filial)
            return Result<DireccionEnvioEnum>.Success(DireccionEnvioEnum.HaciaFilial);

        return Result<DireccionEnvioEnum>.Failure(
            "El envío debe realizarse entre una filial y Tecnología.", ErrorType.Validation);
    }

    private static EnvioResponse ToResponse(Envio envio) => new(
        envio.EnvioId,
        envio.NumeroEnvio,
        envio.UbicacionOrigenId,
        envio.UbicacionDestinoId,
        envio.EstadoEnvioId,
        envio.Direccion,
        envio.UsuarioSolicitanteId,
        envio.Observaciones,
        envio.Transporte?.TipoTransporteId,
        envio.Transporte?.TipoTransporte.Estrategia,
        envio.Transporte?.TipoTransporte.Nombre);

    private static string? NormalizarOpcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    /// <summary>
    /// Un envío se puede editar mientras no haya empezado a moverse. Cada dirección tiene su
    /// estado de partida: la filial prepara en EN_FILIAL y Tecnología en PREPARACION_TECNOLOGIA.
    /// </summary>
    private static bool EsEstadoEditable(string codigo) =>
        codigo is EstadoEnvioCodigos.EnFilial or EstadoEnvioCodigos.EnPreparacionTecnologia;

    /// <summary>
    /// Estar dentro del alcance no basta para editar: un envío que Tecnología prepara para una
    /// filial aparece en el listado de esa filial, y aun así es de Tecnología hasta que sale.
    /// Edita quien lo tiene en la mano, que es distinto de quién puede verlo.
    /// </summary>
    private async Task<Result> VerificarCustodiaAsync(Envio envio, CancellationToken cancellationToken)
    {
        var perfil = await alcance.ResolverPerfilAsync(cancellationToken);
        if (perfil.EsTecnologia()) return Result.Success();

        if (envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnPreparacionTecnologia)
            return Result.Failure(
                "Este envío lo está preparando Tecnología y solo Tecnología puede modificarlo.",
                ErrorType.Forbidden);

        if (perfil == PerfilAlcance.Filial && envio.UbicacionOrigen.FilialExternaId != userContext.AffiliateId)
            return Result.Failure(
                "Solo puede modificar los envíos que originó su filial.", ErrorType.Forbidden);

        return perfil is PerfilAlcance.Filial
            ? Result.Success()
            : Result.Failure("Su perfil no puede modificar envíos.", ErrorType.Forbidden);
    }

    /// <summary>Diferencias legibles entre el envío guardado y lo que llega en la edición.</summary>
    private static List<string> DescribirCambios(
        Envio envio,
        ActualizarEnvioRequest request,
        string? observacionesNuevas,
        IReadOnlyDictionary<int, Ubicacion> ubicaciones)
    {
        var cambios = new List<string>();
        var nombre = (int id) => ubicaciones.TryGetValue(id, out var u) ? u.Nombre : $"#{id}";

        if (envio.UbicacionOrigenId != request.UbicacionOrigenId)
            cambios.Add($"Origen: {nombre(envio.UbicacionOrigenId)} → {nombre(request.UbicacionOrigenId)}.");
        if (envio.UbicacionDestinoId != request.UbicacionDestinoId)
            cambios.Add($"Destino: {nombre(envio.UbicacionDestinoId)} → {nombre(request.UbicacionDestinoId)}.");
        if (!string.Equals(envio.Observaciones, observacionesNuevas, StringComparison.Ordinal))
            cambios.Add("Observaciones actualizadas.");

        return cambios;
    }
}
