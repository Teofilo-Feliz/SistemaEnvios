using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Recepciones;

public sealed class RecepcionService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IValidator<CrearRecepcionRequest> crearValidator,
    IValidator<VerificarEquipoRequest> verificarValidator,
    IValidator<AsignarTecnicoRequest> asignarValidator,
    IUserContext userContext,
    IAlcanceEnvios alcance,
    ICasoEquipoService casos) : IRecepcionService
{
    public async Task<Result<PaginaResponse<IncidenciaRecepcionResponse>>> ListarIncidenciasPorEnvioAsync(
        int envioId, ParametrosPaginaSimple request, CancellationToken cancellationToken = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure)
            return Result<PaginaResponse<IncidenciaRecepcionResponse>>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var pagina = await db.RecepcionEquipos.AsNoTracking()
            .Where(x => x.Recepcion.EnvioId == envioId
                        && x.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.VerificadoConIncidencia)
            .OrderBy(x => x.RecepcionEquipoId)
            .PaginarAsync(request, x => new IncidenciaRecepcionResponse(
                x.EnvioEquipoId,
                x.EnvioEquipo.EquipoId,
                x.EnvioEquipo.Equipo.NumeroSerie,
                x.EnvioEquipo.Equipo.CodigoActivo,
                x.EnvioEquipo.Equipo.Marca,
                x.EnvioEquipo.Equipo.Modelo,
                x.EnvioEquipo.NumeroTicket,
                x.Observaciones,
                x.FechaVerificacion), cancellationToken);

        return Result<PaginaResponse<IncidenciaRecepcionResponse>>.Success(pagina);
    }

    public async Task<Result<RecepcionResponse>> ObtenerPorEnvioAsync(
        int envioId,
        CancellationToken cancellationToken = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<RecepcionResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var recepcion = await db.Recepciones
            .AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .Select(x => new RecepcionResponse(x.RecepcionId, x.EnvioId, x.TecnicoAsignadoUsuarioId, x.TecnicoAsignadoNombre, x.TecnicoAsignadoNumeroEmpleado,
                x.UsuarioQueRecibioId, x.FechaAsignacion, x.FechaRecepcion, x.EstadoRecepcion,
                x.Observaciones, x.UsuarioQueAsignoId))
            .FirstOrDefaultAsync(cancellationToken);

        return recepcion is null
            ? Result<RecepcionResponse>.Failure("La recepción no existe.", ErrorType.NotFound)
            : Result<RecepcionResponse>.Success(recepcion);
    }

    public async Task<Result<int>> CrearAsync(
        CrearRecepcionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await crearValidator.ValidateAsync(request, cancellationToken);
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
        var receptor = await EsQuienRecibeAsync(envio.Direccion, cancellationToken);
        if (receptor.IsFailure) return Result<int>.Failure(receptor.Error!, receptor.ErrorType);

        // La estrategia decide si un EN_TRANSITO ya se puede recibir: el privado llega solo.
        var estrategiaEnvio = await db.Transportes
            .Where(x => x.EnvioId == envio.EnvioId)
            .Select(x => (EstrategiaTransporteEnum?)x.TipoTransporte.Estrategia)
            .FirstOrDefaultAsync(cancellationToken);

        if (Custodia.RecepcionTramiteService.EsDeTramite(envio.Direccion, envio.EstadoEnvio.Codigo, estrategiaEnvio))
            return Result<int>.Failure(Custodia.RecepcionTramiteService.RecibirloEnRecibirDeTramite, ErrorType.Conflict);
        if (EsDelChofer(envio.Direccion, envio.EstadoEnvio.Codigo))
            return Result<int>.Failure(Custodia.RecepcionFilialService.RecibirloDelChofer, ErrorType.Conflict);

        if (!PermiteCrearRecepcion(envio.Direccion, envio.EstadoEnvio.Codigo, estrategiaEnvio))
            return Result<int>.Failure("El estado actual del envío no permite iniciar la recepción.", ErrorType.Conflict);

        if (await db.Recepciones.AnyAsync(x => x.EnvioId == request.EnvioId, cancellationToken))
            return Result<int>.Failure("El envío ya tiene una recepción.", ErrorType.Conflict);

        // Respaldo: lo institucional que sigue en Transportación es de Trámite y Archivo. Recibirlo
        // sin ellos se puede, pero diciendo por qué; si no, saltarse a Trámite se volvería lo normal.
        var sinTramite = EsRespaldoSinTramite(envio.Direccion, envio.EstadoEnvio.Codigo, estrategiaEnvio);
        if (sinTramite && string.IsNullOrWhiteSpace(request.MotivoSinTramite))
            return Result<int>.Failure(MotivoSinTramiteObligatorio, ErrorType.Validation);

        UsuarioReferencia? tecnico = null;
        if (request.TecnicoAsignadoUsuarioId.HasValue)
        {
            tecnico = await db.UsuariosReferencia.FirstOrDefaultAsync(x => x.UsuarioExternoId == request.TecnicoAsignadoUsuarioId && x.EsTecnico && x.Activo, cancellationToken);
            if (tecnico is null) return Result<int>.Failure("El técnico no existe, está inactivo o no está sincronizado desde AuthManager.", ErrorType.Validation);
        }
        var fechaActual = DateTime.UtcNow;
        var recepcion = new Recepcion
        {
            EnvioId = request.EnvioId,
            UsuarioQueAsignoId = usuarioId,
            TecnicoAsignadoUsuarioId = tecnico?.UsuarioExternoId,
            TecnicoAsignadoNombre = tecnico?.NombreCompleto,
            TecnicoAsignadoNumeroEmpleado = tecnico?.NumeroEmpleado,
            FechaAsignacion = tecnico is not null ? fechaActual : null,
            EstadoRecepcion = tecnico is not null
                ? EstadoRecepcionEnum.Asignada
                : EstadoRecepcionEnum.Pendiente,
            Observaciones = NormalizarOpcional(request.Observaciones),
            FechaCreacion = fechaActual,
            UsuarioCreacionId = usuarioId
        };

        db.Recepciones.Add(recepcion);

        if (sinTramite)
        {
            // Recortado, igual que lo mide el validador.
            var motivo = request.MotivoSinTramite!.Trim();
            new Custodia.RegistroCustodia(db).Registrar(envio.EnvioId, TiposEventoCustodia.RecepcionSinTramite, usuarioId,
                fechaActual, observaciones: motivo);
            db.Notificaciones.Add(Custodia.AvisosDeCustodia.RecepcionSinTramite(envio, motivo, fechaActual));
            TocarEnvio(envio, usuarioId, fechaActual);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Trámite lo recogió mientras tanto (el respaldo toca el envío para chocar).
            db.ChangeTracker.Clear();
            return Result<int>.Failure(
                "El envío fue modificado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }
        return Result<int>.Success(recepcion.RecepcionId);
    }

    private const string MotivoSinTramiteObligatorio =
        "Este envío no lo ha recogido Trámite y Archivo. Indica el motivo para recibirlo directamente desde Transportación.";

    /// <summary>
    /// Institucional hacia Tecnología que sigue en Transportación: le toca a Trámite y Archivo, y
    /// Tecnología solo lo recibe por respaldo, con motivo.
    /// </summary>
    private static bool EsRespaldoSinTramite(DireccionEnvioEnum direccion, string codigoEstado, EstrategiaTransporteEnum? estrategia) =>
        direccion == DireccionEnvioEnum.HaciaTecnologia
        && codigoEstado == EstadoEnvioCodigos.RecibidoPorTransportacion
        && estrategia == EstrategiaTransporteEnum.TransportacionInstitucional;

    /// <summary>
    /// Cambia la versión del envío para que una recogida o entrega de Trámite que corra a la vez
    /// choque al guardar, en vez de quedar las dos.
    /// </summary>
    private static void TocarEnvio(Envio envio, Guid usuarioId, DateTime fecha)
    {
        envio.FechaModificacion = fecha;
        envio.UsuarioModificacionId = usuarioId;
    }

    public async Task<Result> VerificarEquipoAsync(
        VerificarEquipoRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await verificarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);

        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var recepcion = await db.Recepciones
            .Include(x => x.Envio)
            .ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.RecepcionId == request.RecepcionId, cancellationToken);

        if (recepcion is null)
            return Result.Failure("La recepción no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(recepcion.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        var receptor = await EsQuienRecibeAsync(recepcion.Envio.Direccion, cancellationToken);
        if (receptor.IsFailure) return receptor;

        if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.Completada or EstadoRecepcionEnum.CompletadaConIncidencia)
            return Result.Failure("La recepción ya fue completada.", ErrorType.Conflict);

        // La estrategia decide si un EN_TRANSITO se puede recibir ya: el privado llega solo.
        var estrategia = await db.Transportes
            .Where(x => x.EnvioId == recepcion.EnvioId)
            .Select(x => (EstrategiaTransporteEnum?)x.TipoTransporte.Estrategia)
            .FirstOrDefaultAsync(cancellationToken);

        // También una recepción abierta antes del despliegue: se continúa solo por la vía nueva.
        if (Custodia.RecepcionTramiteService.EsDeTramite(recepcion.Envio.Direccion, recepcion.Envio.EstadoEnvio.Codigo, estrategia))
            return Result.Failure(Custodia.RecepcionTramiteService.RecibirloEnRecibirDeTramite, ErrorType.Conflict);
        if (EsDelChofer(recepcion.Envio.Direccion, recepcion.Envio.EstadoEnvio.Codigo))
            return Result.Failure(Custodia.RecepcionFilialService.RecibirloDelChofer, ErrorType.Conflict);

        if (!PermiteVerificar(recepcion.Envio.Direccion, recepcion.Envio.EstadoEnvio.Codigo, estrategia))
            return Result.Failure("El estado actual del envío no permite verificar equipos.", ErrorType.Conflict);

        var equipoValido = await db.EnvioEquipos.AnyAsync(
            x => x.EnvioEquipoId == request.EnvioEquipoId && x.EnvioId == recepcion.EnvioId,
            cancellationToken);
        if (!equipoValido)
            return Result.Failure("El equipo no pertenece al envío.", ErrorType.Validation);

        if (await db.RecepcionEquipos.AnyAsync(x => x.EnvioEquipoId == request.EnvioEquipoId, cancellationToken))
            return Result.Failure("El equipo ya fue verificado.", ErrorType.Conflict);

        // Se reportó como faltante en el camino: darlo por conforme borra esa pérdida, así que no
        // se acepta sin decir cómo apareció.
        if (request.Estado == EstadoRecepcionEquipoEnum.Verificado
            && string.IsNullOrWhiteSpace(request.Observaciones)
            && await EsFaltanteReportadoAsync(request.EnvioEquipoId, cancellationToken))
            return Result.Failure("Este equipo se reportó como faltante en el camino. Si llegó, explica cómo apareció; si no, márcalo con incidencia.", ErrorType.Validation);

        var fechaActual = DateTime.UtcNow;
        db.RecepcionEquipos.Add(new RecepcionEquipo
        {
            RecepcionId = request.RecepcionId,
            EnvioEquipoId = request.EnvioEquipoId,
            EstadoRecepcionEquipo = request.Estado,
            FechaVerificacion = fechaActual,
            Observaciones = NormalizarOpcional(request.Observaciones),
            FechaCreacion = fechaActual,
            UsuarioCreacionId = usuarioId
        });

        recepcion.EstadoRecepcion = EstadoRecepcionEnum.EnProceso;
        recepcion.FechaModificacion = fechaActual;
        recepcion.UsuarioModificacionId = usuarioId;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> AsignarTecnicoAsync(
        AsignarTecnicoRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await asignarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var recepcion = await db.Recepciones.FindAsync([request.RecepcionId], cancellationToken);
        if (recepcion is null)
            return Result.Failure("La recepción no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(recepcion.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (await EsDeTramiteAsync(recepcion.EnvioId, cancellationToken))
            return Result.Failure(Custodia.RecepcionTramiteService.RecibirloEnRecibirDeTramite, ErrorType.Conflict);
        if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.EnProceso or
            EstadoRecepcionEnum.Completada or
            EstadoRecepcionEnum.CompletadaConIncidencia)
            return Result.Failure("La recepción ya inició y no admite reasignación.", ErrorType.Conflict);

        var fecha = DateTime.UtcNow;
        var tecnico = await db.UsuariosReferencia.FirstOrDefaultAsync(x => x.UsuarioExternoId == request.TecnicoAsignadoUsuarioId && x.EsTecnico && x.Activo, cancellationToken);
        if (tecnico is null) return Result.Failure("El técnico no existe, está inactivo o no está sincronizado desde AuthManager.", ErrorType.Validation);
        recepcion.TecnicoAsignadoUsuarioId = tecnico.UsuarioExternoId;
        recepcion.TecnicoAsignadoNombre = tecnico.NombreCompleto;
        recepcion.TecnicoAsignadoNumeroEmpleado = tecnico.NumeroEmpleado;
        recepcion.FechaAsignacion = fecha;
        recepcion.EstadoRecepcion = EstadoRecepcionEnum.Asignada;
        recepcion.FechaModificacion = fecha;
        recepcion.UsuarioModificacionId = usuarioId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> CompletarAsync(
        int recepcionId,
        CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var recepcion = await db.Recepciones
            .Include(x => x.Envio)
            .ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.RecepcionId == recepcionId, cancellationToken);

        if (recepcion is null)
            return Result.Failure("La recepción no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(recepcion.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        var receptor = await EsQuienRecibeAsync(recepcion.Envio.Direccion, cancellationToken);
        if (receptor.IsFailure) return receptor;

        if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.Completada or EstadoRecepcionEnum.CompletadaConIncidencia)
            return Result.Failure("La recepción ya fue completada.", ErrorType.Conflict);

        if (await EsDeTramiteAsync(recepcion.EnvioId, cancellationToken))
            return Result.Failure(Custodia.RecepcionTramiteService.RecibirloEnRecibirDeTramite, ErrorType.Conflict);
        if (EsDelChofer(recepcion.Envio.Direccion, recepcion.Envio.EstadoEnvio.Codigo))
            return Result.Failure(Custodia.RecepcionFilialService.RecibirloDelChofer, ErrorType.Conflict);

        var totalEquipos = await db.EnvioEquipos.CountAsync(
            x => x.EnvioId == recepcion.EnvioId,
            cancellationToken);
        if (totalEquipos == 0)
            return Result.Failure("El envío no tiene equipos registrados.", ErrorType.Conflict);

        var equiposVerificados = await db.RecepcionEquipos.CountAsync(
            x => x.RecepcionId == recepcionId,
            cancellationToken);
        if (equiposVerificados != totalEquipos)
            return Result.Failure("Aún existen equipos pendientes de verificación.", ErrorType.Conflict);

        // El cierre (estado final, historial, traslado, ubicación, casos, reservas) es el mismo que usa
        // la confirmación de lo que entrega Trámite; vive en CierreRecepcion para no duplicarlo.
        var cierre = await CierreRecepcion.AplicarAsync(
            db, recepcion, usuarioId, DateTime.UtcNow, observacionHistorial: null, casos, cancellationToken);
        if (cierre.IsFailure) return cierre;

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

    public async Task<Result<RecepcionLoteResponse>> RecibirLoteAsync(
        RecibirLoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
            return Result<RecepcionLoteResponse>.Failure("Indique al menos un envío.", ErrorType.Validation);
        if (ids.Count > RecibirLoteRequest.MaximoEnvios)
            return Result<RecepcionLoteResponse>.Failure(
                $"Se pueden recibir hasta {RecibirLoteRequest.MaximoEnvios} envíos por lote.", ErrorType.Validation);
        if (userContext.UserId is null)
            return Result<RecepcionLoteResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envios = await db.Envios.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId))
            .Select(x => new { x.EnvioId, x.NumeroEnvio, x.Direccion })
            .ToDictionaryAsync(x => x.EnvioId, cancellationToken);

        var recibidos = new List<int>();
        var omitidos = new List<EnvioOmitidoLoteResponse>();
        foreach (var envioId in ids)
        {
            if (!envios.TryGetValue(envioId, out var envio))
            {
                omitidos.Add(new(envioId, null, "El envío no existe."));
                continue;
            }

            var motivo = await MotivoParaNoRecibirEnLoteAsync(envio.EnvioId, envio.NumeroEnvio, envio.Direccion, cancellationToken)
                         ?? await RecibirConformeAsync(envio.EnvioId, cancellationToken);
            if (motivo is null) recibidos.Add(envio.EnvioId);
            else omitidos.Add(new(envio.EnvioId, envio.NumeroEnvio, motivo));
        }

        return Result<RecepcionLoteResponse>.Success(new RecepcionLoteResponse(recibidos, omitidos));
    }

    /// <summary>
    /// Lo que saca a un envío del lote antes de tocarlo. El lote da todo por conforme, así que
    /// cualquier cosa que alguien haya reportado —un faltante en el camino, un daño anotado, un
    /// equipo ya marcado con incidencia en una recepción empezada— exige mirarlo en su pantalla.
    /// Tampoco entra lo que Trámite y Archivo no ha recogido: recibirlo sin ellos pide un motivo
    /// que el lote no pregunta. Si la recepción de respaldo ya se abrió (con su motivo), sí entra.
    /// Y nada de lo que Trámite entregó o trajo: eso va por «Recibir de Trámite».
    /// </summary>
    private async Task<string?> MotivoParaNoRecibirEnLoteAsync(int envioId, string numeroEnvio, DireccionEnvioEnum direccion, CancellationToken ct)
    {
        if (direccion != DireccionEnvioEnum.HaciaTecnologia)
            return "En lote solo se reciben envíos que llegan a Tecnología.";

        // Lo de Trámite pide verificar equipo por equipo con su QR, su código o un motivo.
        if (await EsDeTramiteAsync(envioId, ct))
            return Custodia.RecepcionTramiteService.RecibirloEnRecibirDeTramite;

        if (await db.Incidencias.AnyAsync(x => x.EnvioId == envioId, ct))
            return "Tiene incidencias reportadas: recíbalo en su pantalla, equipo por equipo.";

        var recepcion = await db.Recepciones.AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .Select(x => new { x.RecepcionId, x.EstadoRecepcion })
            .FirstOrDefaultAsync(ct);
        if (recepcion is null)
        {
            var actual = await db.Envios.AsNoTracking()
                .Where(x => x.EnvioId == envioId)
                .Select(x => new
                {
                    x.EstadoEnvio.Codigo,
                    Estrategia = x.Transporte == null ? (EstrategiaTransporteEnum?)null : x.Transporte.TipoTransporte.Estrategia
                })
                .FirstAsync(ct);
            return EsRespaldoSinTramite(direccion, actual.Codigo, actual.Estrategia)
                ? $"El envío {numeroEnvio} no lo ha recogido Trámite y Archivo: recíbelo de forma individual indicando el motivo."
                : null;
        }

        if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.Completada or EstadoRecepcionEnum.CompletadaConIncidencia)
            return "La recepción ya fue completada.";

        if (await db.RecepcionEquipos.AnyAsync(x => x.RecepcionId == recepcion.RecepcionId
                && x.EstadoRecepcionEquipo == EstadoRecepcionEquipoEnum.VerificadoConIncidencia, ct))
            return "Su recepción ya tiene equipos marcados con incidencia: complétela en su pantalla.";

        return null;
    }

    /// <summary>
    /// Recibe un envío entero como conforme, por los mismos pasos que la pantalla de recepción
    /// (crear, verificar cada equipo, completar), para que valgan las mismas reglas. Va en una
    /// transacción: si un paso falla, el envío queda como estaba y no con media recepción hecha.
    /// Devuelve el motivo del fallo, o null si se recibió.
    /// </summary>
    private async Task<string?> RecibirConformeAsync(int envioId, CancellationToken ct)
    {
        try
        {
            await Custodia.EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                var recepcionId = await db.Recepciones
                    .Where(x => x.EnvioId == envioId)
                    .Select(x => (int?)x.RecepcionId)
                    .FirstOrDefaultAsync(ct);
                if (recepcionId is null)
                {
                    var creada = await CrearAsync(new CrearRecepcionRequest { EnvioId = envioId }, ct);
                    if (creada.IsFailure) throw new Custodia.OperacionRevertida(Result.Failure(creada.Error!, creada.ErrorType));
                    recepcionId = creada.Value;
                }

                var pendientes = await db.EnvioEquipos
                    .Where(x => x.EnvioId == envioId
                        && !db.RecepcionEquipos.Any(r => r.RecepcionId == recepcionId && r.EnvioEquipoId == x.EnvioEquipoId))
                    .Select(x => x.EnvioEquipoId)
                    .ToListAsync(ct);
                foreach (var envioEquipoId in pendientes)
                {
                    var verificado = await VerificarEquipoAsync(new VerificarEquipoRequest
                    {
                        RecepcionId = recepcionId.Value,
                        EnvioEquipoId = envioEquipoId,
                        Estado = EstadoRecepcionEquipoEnum.Verificado
                    }, ct);
                    if (verificado.IsFailure) throw new Custodia.OperacionRevertida(verificado);
                }

                var completada = await CompletarAsync(recepcionId.Value, ct);
                if (completada.IsFailure) throw new Custodia.OperacionRevertida(completada);
            }, ct);
            return null;
        }
        catch (Custodia.OperacionRevertida revertida)
        {
            // Lo que quedó sin guardar de este envío no debe colarse en el guardado del siguiente.
            db.ChangeTracker.Clear();
            return revertida.Resultado.Error;
        }
    }

    /// <summary>
    /// Si el envío es de Trámite pendiente de confirmar (<see cref="Custodia.RecepcionTramiteService.EsDeTramite"/>),
    /// que solo se recibe por «Recibir de Trámite».
    /// </summary>
    private async Task<bool> EsDeTramiteAsync(int envioId, CancellationToken ct)
    {
        var envio = await db.Envios.AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .Select(x => new
            {
                x.Direccion,
                x.EstadoEnvio.Codigo,
                Estrategia = x.Transporte == null ? (EstrategiaTransporteEnum?)null : x.Transporte.TipoTransporte.Estrategia
            })
            .FirstOrDefaultAsync(ct);
        return envio is not null && Custodia.RecepcionTramiteService.EsDeTramite(envio.Direccion, envio.Codigo, envio.Estrategia);
    }

    /// <summary>
    /// Lo que va hacia una filial y todavía no se recibe (en camino o entregado por el chofer): se
    /// recibe en «Recibir envíos» de la filial, con el QR o el código del chofer, o sin ellos con
    /// motivo (RecepcionFilialService). Aquí no, ni siquiera una recepción empezada antes: sería
    /// recibir sin prueba de que el chofer estaba delante.
    /// </summary>
    private static bool EsDelChofer(DireccionEnvioEnum direccion, string codigoEstado) =>
        direccion == DireccionEnvioEnum.HaciaFilial
        && codigoEstado is EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.PendienteRecepcionFilial;

    private Task<bool> EsFaltanteReportadoAsync(int envioEquipoId, CancellationToken ct) =>
        db.Incidencias.AnyAsync(x => x.EnvioEquipoId == envioEquipoId && x.Tipo == TiposIncidencia.Faltante, ct);

    private static bool PermiteCrearRecepcion(
        DireccionEnvioEnum direccion,
        string codigoEstado,
        EstrategiaTransporteEnum? estrategia) =>
        direccion switch
        {
            // Interno: la recepción arranca en RECIBIDO_TRANSPORTACION, cuando Transportación
            // confirma la llegada. Privado: llega solo desde la filial, así que no hay un "llegó"
            // separado del "lo recibí" —los hace Tecnología en el mismo momento, igual que la
            // filial en el sentido contrario—, y arranca ya en EN_TRANSITO.
            //
            // Con Trámite y Archivo: lo que Trámite entregó o trajo (ENTREGADO_TECNOLOGIA,
            // RECIBIDO_TRAMITE_ARCHIVO) no entra aquí, se recibe en «Recibir de Trámite»
            // (RecepcionTramiteService). RECIBIDO_TRANSPORTACION institucional es el respaldo si
            // Trámite no lo recogió, que CrearAsync solo admite con motivo.
            //
            // ESPERA_TECNOLOGIA y EN_REVISION se conservan por los envíos que quedaron ahí con el
            // flujo anterior; ninguno nuevo vuelve a pasar por ellos.
            DireccionEnvioEnum.HaciaTecnologia =>
                codigoEstado is EstadoEnvioCodigos.RecibidoPorTransportacion
                    or EstadoEnvioCodigos.EnEsperaDeTecnologia
                    or EstadoEnvioCodigos.EnProcesoDeRevision
                || (codigoEstado == EstadoEnvioCodigos.EnTransito
                    && estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia),
            // La filial recibe cuando el chofer marcó la entrega (PENDIENTE_RECEPCION_FILIAL) y
            // también desde EN_TRANSITO, por si el chofer no la marcó: tener los equipos delante
            // es lo que cuenta, y frenarla ahí dejaría el envío trabado.
            DireccionEnvioEnum.HaciaFilial =>
                codigoEstado is EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.PendienteRecepcionFilial
                    or EstadoEnvioCodigos.RecibidoEnFilial,
            _ => false
        };

    /// <summary>
    /// Qué estados admiten verificar equipo por equipo.
    /// </summary>
    /// <remarks>
    /// EN_TRANSITO se admite hacia Tecnología <b>solo si el transporte es privado</b>. Ese envío
    /// va de la filial directo a Tecnología sin pasar por Transportación, así que nadie confirma
    /// su llegada por él: cuando Tecnología lo tiene delante, lo recibe. Un institucional en
    /// EN_TRANSITO sigue en la carretera y es de Transportación, por eso la estrategia decide y
    /// no basta con el estado.
    /// </remarks>
    private static bool PermiteVerificar(
        DireccionEnvioEnum direccion,
        string codigoEstado,
        EstrategiaTransporteEnum? estrategia) =>
        direccion switch
        {
            DireccionEnvioEnum.HaciaTecnologia =>
                codigoEstado is EstadoEnvioCodigos.RecibidoPorTransportacion
                    or EstadoEnvioCodigos.EnProcesoDeRevision
                || (codigoEstado == EstadoEnvioCodigos.EnTransito
                    && estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia),
            DireccionEnvioEnum.HaciaFilial => codigoEstado is EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.PendienteRecepcionFilial
                or EstadoEnvioCodigos.RecibidoEnFilial,
            _ => false
        };

    /// <summary>
    /// La recepción la registra quien tiene los equipos delante: la filial de destino en la vuelta,
    /// Tecnología en la ida. Desde otro sitio se cerraría la custodia del chofer sin que nadie en
    /// destino viera los equipos. El alcance ya garantiza que la filial sea la del envío.
    /// </summary>
    private async Task<Result> EsQuienRecibeAsync(DireccionEnvioEnum direccion, CancellationToken ct)
    {
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil == PerfilAlcance.Global) return Result.Success();
        return direccion == DireccionEnvioEnum.HaciaFilial
            ? perfil == PerfilAlcance.Filial
                ? Result.Success()
                : Result.Failure("La recepción de este envío la registra la filial de destino.", ErrorType.Forbidden)
            : perfil == PerfilAlcance.Tecnologia
                ? Result.Success()
                : Result.Failure("La recepción de este envío la registra Tecnología.", ErrorType.Forbidden);
    }

    private static string? NormalizarOpcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
