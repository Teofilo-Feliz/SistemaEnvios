using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Estados;

public sealed class EstadoEnvioService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext userContext,
    IAlcanceEnvios alcance) : IEstadoEnvioService
{
    public async Task<Result<EstadoEnvioResponse>> ObtenerAsync(int estadoId, CancellationToken cancellationToken = default)
    {
        var estado = await db.EstadosEnvio.AsNoTracking().Where(x => x.EstadoEnvioId == estadoId)
            .Select(x => new EstadoEnvioResponse(x.EstadoEnvioId, x.Codigo, x.Nombre, x.Descripcion, x.EsFinal, x.Activo, EstadoEnvioCodigos.DePaso.Contains(x.Codigo), x.HorasAtencion, x.HorasAtrasado))
            .FirstOrDefaultAsync(cancellationToken);
        return estado is null ? Result<EstadoEnvioResponse>.Failure("El estado no existe.", ErrorType.NotFound) : Result<EstadoEnvioResponse>.Success(estado);
    }

    public async Task<Result<PaginaResponse<EstadoEnvioResponse>>> ListarAsync(ConsultarCatalogoRequest request, CancellationToken cancellationToken = default)
    {
        var query = db.EstadosEnvio.AsNoTracking();
        if (request.SoloActivos) query = query.Where(x => x.Activo);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = request.Search.Trim();
            query = query.Where(x => x.Nombre.Contains(termino) || x.Codigo.Contains(termino));
        }
        var pagina = await query.OrderBy(x => x.Nombre).ThenBy(x => x.EstadoEnvioId)
            .PaginarAsync(request, x => new EstadoEnvioResponse(x.EstadoEnvioId, x.Codigo, x.Nombre, x.Descripcion, x.EsFinal, x.Activo, EstadoEnvioCodigos.DePaso.Contains(x.Codigo), x.HorasAtencion, x.HorasAtrasado), cancellationToken);
        return Result<PaginaResponse<EstadoEnvioResponse>>.Success(pagina);
    }

    public async Task<Result> CambiarAsync(CambiarEstadoEnvioRequest request, CancellationToken cancellationToken = default)
    {
        if (request.EnvioId <= 0 || request.EstadoDestinoId <= 0)
            return Result.Failure("El envío y el estado destino son requeridos.", ErrorType.Validation);
        if (request.Observaciones?.Length > 2000)
            return Result.Failure("Las observaciones no pueden exceder los 2000 caracteres.", ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envio = await db.Envios.Include(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId, cancellationToken);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        // Transportación ve, solo para consulta, lo que Trámite recogió con faltantes: ya no es de su tramo.
        if (await alcance.ResolverPerfilAsync(cancellationToken) == PerfilAlcance.Transportacion
            && !EstadoEnvioCodigos.EtapasTransportacion.Contains(envio.EstadoEnvio.Codigo))
            return Result.Failure(SoloConsultaTransportacion, ErrorType.Forbidden);
        if (envio.EstadoEnvio.EsFinal) return Result.Failure("El envío está finalizado y no admite cambios.", ErrorType.Conflict);
        // Mientras el chofer tiene (o está recibiendo) el envío, cada cambio va con su asignación y su
        // QR. Moverlo a mano dejaría una asignación activa con el QR vivo y sin nadie a cargo.
        if (envio.EstadoEnvio.Codigo is EstadoEnvioCodigos.EntregadoAChofer or EstadoEnvioCodigos.RecibidoPorChofer
            or EstadoEnvioCodigos.PendienteRecepcionFilial)
            return Result.Failure("El envío está bajo custodia del chofer; su estado cambia desde la entrega, no a mano.", ErrorType.Conflict);
        // La entrega en la sede la marca el chofer y la confirma Transportación (token del lote,
        // cierre de la asignación, aviso a Trámite). Se revisa antes que la asignación activa para
        // que el mensaje diga qué hacer, y cubre también un envío que quedó ahí sin chofer a cargo.
        if (envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion)
            return Result.Failure(SoloEntregaEnSede, ErrorType.Conflict);
        // Lo mismo en tránsito: si un chofer lo tiene, lo mueven su entrega, la recepción o una
        // incidencia. A mano quedaría la asignación activa sin nadie que la cierre.
        if (await db.AsignacionesChofer.AnyAsync(x => x.EnvioId == envio.EnvioId && x.Activa, cancellationToken))
            return Result.Failure("Un chofer tiene este envío a su cargo; su estado cambia con la entrega o la recepción, no a mano.", ErrorType.Conflict);
        var destino = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.EstadoEnvioId == request.EstadoDestinoId && x.Activo, cancellationToken);
        if (destino is null) return Result.Failure("El estado no existe o está inactivo.", ErrorType.NotFound);
        // Los pasos de Trámite y Archivo van con su traslado (quién lo lleva y cuándo lo entregó).
        // A mano quedaría "Recibido por Trámite" sin nadie a cargo, o entregado sin entrega.
        if (EstadosDeTramite.Contains(envio.EstadoEnvio.Codigo) || EstadosDeTramite.Contains(destino.Codigo))
            return Result.Failure(SoloPorTramite, ErrorType.Conflict);
        // Fijarlo a mano dejaría "entregado en la sede, por confirmar" sin token ni código: nadie
        // podría confirmarlo con el QR.
        if (destino.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion)
            return Result.Failure(SoloEntregaEnSede, ErrorType.Conflict);
        if (envio.EstadoEnvioId == destino.EstadoEnvioId) return Result.Failure("El envío ya se encuentra en el estado indicado.", ErrorType.Conflict);
        if (!PerteneceAlFlujo(envio.Direccion, destino.Codigo)) return Result.Failure("El estado indicado no pertenece a la dirección de este envío.", ErrorType.Validation);
        // ENTREGADO_TRANSPORTACION es el flujo anterior, retirado en la Fase 7. Si un envío quedó ahí
        // (sin chofer, el script de migración no lo mueve y la transición sigue activa), sacarlo a
        // ruta a mano lo dejaría en tránsito sin nadie a cargo.
        if (envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATransportacion)
            return Result.Failure("Este envío quedó del flujo de entrega anterior: asígnele el chofer en su transporte y pida a Tecnología que lo pase a la custodia por chofer.", ErrorType.Conflict);
        if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == destino.EstadoEnvioId && x.Activo, cancellationToken))
            return Result.Failure("La transición de estado no está permitida.", ErrorType.Conflict);
        var requisitos = await ValidarRequisitosAsync(envio.EnvioId, destino.Codigo, cancellationToken);
        if (requisitos.IsFailure) return requisitos;

        AplicarCambio(envio, destino, usuarioId, request.Observaciones);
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

    // La entrega del envío interno al chofer ya no vive aquí: la hace EntregaChoferService, que
    // además crea la asignación y el QR. EN_FILIAL -> ENTREGADO_TRANSPORTACION quedó retirado.

    public async Task<Result> EntregarTransportePrivadoAsync(int envioId, string? observaciones = null, CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var envio = await db.Envios.Include(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (envio.Direccion != DireccionEnvioEnum.HaciaTecnologia || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnFilial) return Result.Failure("El envío no está preparado para salir de la filial.", ErrorType.Conflict);
        if (!await db.EnvioEquipos.AnyAsync(x => x.EnvioId == envioId, cancellationToken)) return Result.Failure("No se puede despachar un envío sin equipos.", ErrorType.Conflict);
        var transporte = await db.Transportes.Include(x => x.TipoTransporte).Include(x => x.Privado).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (transporte?.TipoTransporte.Estrategia != EstrategiaTransporteEnum.EntregaDirectaTecnologia || transporte.Privado is null) return Result.Failure("El envío no tiene un transporte privado válido.", ErrorType.Conflict);
        var estados = await db.EstadosEnvio.Where(x => x.Activo && (x.Codigo == EstadoEnvioCodigos.DespachadoTransportePrivado || x.Codigo == EstadoEnvioCodigos.EnTransito)).ToDictionaryAsync(x => x.Codigo, cancellationToken);
        if (!estados.TryGetValue(EstadoEnvioCodigos.DespachadoTransportePrivado, out var despachado) || !estados.TryGetValue(EstadoEnvioCodigos.EnTransito, out var transito)) return Result.Failure("El flujo privado no está configurado.", ErrorType.Conflict);
        if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == despachado.EstadoEnvioId && x.Activo, cancellationToken) || !await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == despachado.EstadoEnvioId && x.EstadoDestinoId == transito.EstadoEnvioId && x.Activo, cancellationToken)) return Result.Failure("Las transiciones del flujo privado no están configuradas.", ErrorType.Conflict);
        var fecha = DateTime.UtcNow; transporte.Privado.FechaEntrega ??= fecha; transporte.Privado.UsuarioQueEntregoId ??= usuarioId;
        AplicarCambio(envio, despachado, usuarioId, observaciones ?? "Entrega registrada al responsable privado.");
        AplicarCambio(envio, transito, usuarioId, "Envío privado puesto en tránsito hacia Tecnología.");
        await unitOfWork.SaveChangesAsync(cancellationToken); return Result.Success();
    }

    public async Task<Result> RegistrarLlegadaTecnologiaAsync(int envioId, string? observaciones = null, CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var envio = await db.Envios.Include(x => x.EstadoEnvio).Include(x => x.Transporte!).ThenInclude(x => x.TipoTransporte).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (envio.Direccion != DireccionEnvioEnum.HaciaTecnologia || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnTransito || envio.Transporte is null) return Result.Failure("El envío no está en tránsito hacia Tecnología.", ErrorType.Conflict);
        // Interno: la llegada termina en RECIBIDO_TRANSPORTACION, de donde Trámite y Archivo lo
        // recoge para llevarlo a Tecnología. Privado: no pasa por Transportación, así que conserva
        // su ruta por ESPERA_TECNOLOGIA.
        if (envio.Transporte.TipoTransporte.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            var recibido = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.Codigo == EstadoEnvioCodigos.RecibidoPorTransportacion && x.Activo, cancellationToken);
            if (recibido is null || !await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == recibido.EstadoEnvioId && x.Activo, cancellationToken))
                return Result.Failure("El flujo de llegada institucional no está configurado.", ErrorType.Conflict);
            // Con la custodia por chofer, quien da el envío por entregado en la sede es el chofer
            // que lo tiene ("Entregué en la sede"). Registrar la llegada en su nombre cerraría su
            // custodia sin que entregara nada, y el sistema dejaría de saber quién tiene los equipos.
            // Solo los envíos del flujo anterior, sin chofer a cargo, se confirman aquí.
            var aCargo = await db.AsignacionesChofer.AsNoTracking()
                .Where(x => x.EnvioId == envio.EnvioId && x.Activa)
                .Select(x => x.ChoferInterno.NombreCompleto)
                .FirstOrDefaultAsync(cancellationToken);
            if (aCargo is not null)
                return Result.Failure($"El envío está a cargo del chofer {aCargo}. Él debe darlo por entregado desde su teléfono, con \"Entregué en la sede\".", ErrorType.Conflict);
            AplicarCambio(envio, recibido, usuarioId, observaciones ?? "Envío recibido en el punto logístico.");
            // Quien sigue es Trámite y Archivo: lo recoge en Transportación y lo lleva a Tecnología.
            db.Notificaciones.Add(Custodia.AvisosDeCustodia.DisponibleParaTramite(envio, DateTime.UtcNow));
        }
        else
        {
            var espera = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.Codigo == EstadoEnvioCodigos.EnEsperaDeTecnologia && x.Activo, cancellationToken);
            if (espera is null) return Result.Failure("El estado de espera de Tecnología no está configurado.", ErrorType.Conflict);
            if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == espera.EstadoEnvioId && x.Activo, cancellationToken))
                return Result.Failure("El flujo de llegada privada no está configurado.", ErrorType.Conflict);
            AplicarCambio(envio, espera, usuarioId, "Envío disponible para procesamiento de Tecnología.");
            // Privado: no pasa por Transportación ni por Trámite; el aviso va directo a Tecnología.
            db.Notificaciones.Add(Custodia.AvisosDeCustodia.DisponibleParaTecnologia(envio, DateTime.UtcNow));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken); return Result.Success();
    }

    public async Task<Result> ConfirmarLlegadaTransportacionAsync(int envioId, string? observaciones = null, CancellationToken cancellationToken = default)
    {
        var estrategia = await db.Transportes.Where(x=>x.EnvioId==envioId).Select(x=>(EstrategiaTransporteEnum?)x.TipoTransporte.Estrategia).FirstOrDefaultAsync(cancellationToken);
        if (estrategia != EstrategiaTransporteEnum.TransportacionInstitucional) return Result.Failure("Solo Transportación puede confirmar la llegada de envíos internos.",ErrorType.Conflict);
        return await RegistrarLlegadaTecnologiaAsync(envioId,observaciones,cancellationToken);
    }

    /// <summary>
    /// Tecnología confirma la entrega a Transportación. Deja el envío en EN_TRANSPORTACION, que
    /// es de donde Transportación lo toma para asignarle chofer.
    /// </summary>
    public async Task<Result> DespacharDesdeTecnologiaAsync(int envioId, string? observaciones = null, CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var envio = await db.Envios.Include(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
        if (envio is null) return Result.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (envio.Direccion != DireccionEnvioEnum.HaciaFilial || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnPreparacionTecnologia)
            return Result.Failure("El envío no está preparado para esta operación.", ErrorType.Conflict);
        if (!await db.EnvioEquipos.AnyAsync(x => x.EnvioId == envioId, cancellationToken)) return Result.Failure("No se puede despachar un envío sin equipos.", ErrorType.Conflict);

        var estados = await db.EstadosEnvio
            .Where(x => x.Activo && (x.Codigo == EstadoEnvioCodigos.DespachadoPorTecnologia || x.Codigo == EstadoEnvioCodigos.EnTransportacion))
            .ToDictionaryAsync(x => x.Codigo, cancellationToken);
        if (!estados.TryGetValue(EstadoEnvioCodigos.DespachadoPorTecnologia, out var despachado) ||
            !estados.TryGetValue(EstadoEnvioCodigos.EnTransportacion, out var enTransportacion))
            return Result.Failure("El flujo de despacho no está configurado.", ErrorType.Conflict);
        if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == despachado.EstadoEnvioId && x.Activo, cancellationToken))
            return Result.Failure("La transición de entrega a Transportación no está configurada.", ErrorType.Conflict);

        AplicarCambio(envio, despachado, usuarioId, observaciones ?? "Tecnología entregó el envío a Transportación.");
        if (!await db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == envio.EstadoEnvioId && x.EstadoDestinoId == enTransportacion.EstadoEnvioId && x.Activo, cancellationToken))
            return Result.Failure("La transición de recepción en Transportación no está configurada.", ErrorType.Conflict);
        AplicarCambio(envio, enTransportacion, usuarioId, "Transportación recibió el envío y debe asignarle chofer.");
        // Transportación se entera al momento (campana y toast). La fecha va después de la del
        // historial: el aviso se cierra con el primer cambio de estado posterior a él.
        db.Notificaciones.Add(Custodia.AvisosDeCustodia.PorAsignarChofer(envio, DateTime.UtcNow));

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private void AplicarCambio(Envio envio, EstadoEnvio destino, Guid usuarioId, string? observaciones)
    {
        var fecha = DateTime.UtcNow;
        envio.EstadoEnvioId = destino.EstadoEnvioId;
        envio.FechaFinalizacion = destino.EsFinal ? fecha : null;
        envio.FechaModificacion = fecha;
        envio.UsuarioModificacionId = usuarioId;
        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId,
            EstadoEnvioId = destino.EstadoEnvioId,
            UbicacionId = DeterminarUbicacion(envio, destino.Codigo),
            UsuarioId = usuarioId,
            Fecha = fecha,
            Observaciones = NormalizarOpcional(observaciones),
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        });
    }

    private async Task<Result> ValidarRequisitosAsync(int envioId, string codigoDestino, CancellationToken cancellationToken)
    {
        if (codigoDestino is EstadoEnvioCodigos.EntregadoATransportacion or EstadoEnvioCodigos.DespachadoPorTecnologia)
        {
            if (!await db.EnvioEquipos.AnyAsync(x => x.EnvioId == envioId, cancellationToken)) return Result.Failure("No se puede despachar un envío sin equipos.", ErrorType.Conflict);
            var transporte = await db.Transportes.Include(x => x.Interno).FirstOrDefaultAsync(x => x.EnvioId == envioId, cancellationToken);
            if (transporte is null) return Result.Failure("No se puede despachar un envío sin transporte registrado.", ErrorType.Conflict);
            if (codigoDestino == EstadoEnvioCodigos.EntregadoATransportacion)
            {
                if (transporte.Interno is null) return Result.Failure("El envío no tiene transporte interno registrado.", ErrorType.Conflict);
                transporte.Interno.FechaEntregaTransportacion ??= DateTime.UtcNow;
            }
        }
        // El despacho privado no pasa por el chofer. Permitirlo a mano con un chofer interno
        // sacaría el envío a ruta sin QR, sin confirmación y sin rastro de custodia.
        if (codigoDestino == EstadoEnvioCodigos.DespachadoTransportePrivado
            && !await db.Transportes.AnyAsync(x => x.EnvioId == envioId
                && x.TipoTransporte.Estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia, cancellationToken))
            return Result.Failure("Solo un envío con transporte privado se despacha así. Con chofer interno, entréguelo con el QR.", ErrorType.Conflict);
        if (codigoDestino is EstadoEnvioCodigos.RecibidoPorTecnologia or EstadoEnvioCodigos.RecepcionValidadaEnFilial
            or EstadoEnvioCodigos.RecibidoEnFilial or EstadoEnvioCodigos.RecibidoEnFilialConIncidencia
            or EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia)
            return Result.Failure("El estado final solamente puede establecerse completando la recepción.", ErrorType.Conflict);
        return Result.Success();
    }

    private static int DeterminarUbicacion(Envio envio, string codigoDestino) =>
        codigoDestino is EstadoEnvioCodigos.RecibidoPorTransportacion or EstadoEnvioCodigos.EnEsperaDeTecnologia or
            EstadoEnvioCodigos.PendienteRecepcionTransportacion or
            EstadoEnvioCodigos.RecibidoPorTramiteArchivo or EstadoEnvioCodigos.EntregadoATecnologia or
            EstadoEnvioCodigos.EnProcesoDeRevision or EstadoEnvioCodigos.RecibidoPorTecnologia or
            EstadoEnvioCodigos.PendienteRecepcionFilial or EstadoEnvioCodigos.RecibidoEnFilial or
            EstadoEnvioCodigos.RecepcionValidadaEnFilial
            ? envio.UbicacionDestinoId
            : envio.UbicacionOrigenId;

    private static bool PerteneceAlFlujo(DireccionEnvioEnum direccion, string codigo) => direccion switch
    {
        DireccionEnvioEnum.HaciaTecnologia => codigo is EstadoEnvioCodigos.EnFilial or EstadoEnvioCodigos.EntregadoATransportacion or EstadoEnvioCodigos.DespachadoTransportePrivado or EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.RecibidoPorTransportacion or EstadoEnvioCodigos.RecibidoPorTramiteArchivo or EstadoEnvioCodigos.EntregadoATecnologia or EstadoEnvioCodigos.EnEsperaDeTecnologia or EstadoEnvioCodigos.EnProcesoDeRevision or EstadoEnvioCodigos.RecibidoPorTecnologia or EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia or EstadoEnvioCodigos.IncidenciaEnTransportacion,
        DireccionEnvioEnum.HaciaFilial => codigo is EstadoEnvioCodigos.EnPreparacionTecnologia or EstadoEnvioCodigos.DespachadoPorTecnologia or EstadoEnvioCodigos.EnTransportacion or EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.RecibidoEnFilial or EstadoEnvioCodigos.RecibidoEnFilialConIncidencia or EstadoEnvioCodigos.IncidenciaEnTransportacion,
        _ => false
    };

    /// <summary>
    /// Entrar o salir de estos estados solo lo hacen TramiteService (recoger, entregar) y
    /// RecepcionService (Tecnología recibe), nunca el cambio manual.
    /// </summary>
    private static readonly string[] EstadosDeTramite =
        [EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia];

    private const string SoloPorTramite = "Este paso lo registra Trámite y Archivo desde su pantalla, o Tecnología al recibir.";

    /// <summary>
    /// Entrar a PENDIENTE_RECEPCION_TRANSPORTACION lo hace el chofer ("Entregué en la sede") y salir
    /// de él, Transportación al confirmar; nunca el cambio manual.
    /// </summary>
    private const string SoloEntregaEnSede = "La entrega en la sede la registra el chofer y la confirma Transportación desde su pantalla, no a mano.";

    private const string SoloConsultaTransportacion ="El envío ya salió del tramo de Transportación: solo puede consultarlo.";

    private static string? NormalizarOpcional(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
