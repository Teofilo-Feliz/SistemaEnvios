using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

public sealed class TransporteService(
    SistemaEnviosDbContext db, IUnitOfWork unitOfWork,
    IValidator<CrearTransporteRequest> validator,
    IValidator<ActualizarTransporteRequest> actualizarValidator,
    IUserContext userContext,
    IAlcanceEnvios alcance) : ITransporteService
{
    public async Task<Result<int>> CrearAsync(CrearTransporteRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return Result<int>.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId) return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var envio = await db.Envios.Include(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId, cancellationToken);
        if (envio is null) return Result<int>.Failure("El envío no existe.", ErrorType.NotFound);
        var enAlcanceEnvio = await alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcanceEnvio.IsFailure) return Result<int>.Failure(enAlcanceEnvio.Error!, enAlcanceEnvio.ErrorType);
        if (!PuedeAsignarTransporte(envio.EstadoEnvio.Codigo)) return Result<int>.Failure("El envío ya salió a ruta y no admite asignar transporte.", ErrorType.Conflict);
        if (await db.Transportes.AnyAsync(x => x.EnvioId == request.EnvioId, cancellationToken)) return Result<int>.Failure("El envío ya tiene transporte registrado.", ErrorType.Conflict);
        var tipo = await db.TiposTransporte.FirstOrDefaultAsync(x => x.TipoTransporteId == request.TipoTransporteId && x.Activo, cancellationToken);
        if (tipo is null) return Result<int>.Failure("El tipo de transporte no existe o está inactivo.", ErrorType.Validation);
        if (tipo.Estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia && envio.Direccion != DireccionEnvioEnum.HaciaTecnologia) return Result<int>.Failure("Los envíos de Tecnología a filial solo utilizan transporte interno.", ErrorType.Validation);
        if (envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATransportacion && tipo.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional) return Result<int>.Failure(SoloInternoFlujoAnterior, ErrorType.Validation);
        var detalle = await ValidarDetalleAsync(tipo.Estrategia, request.ChoferInternoId, request.NombreResponsable, request.Parentesco, null, request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable, request.PlacaVehiculo, cancellationToken);
        if (detalle.IsFailure) return Result<int>.Failure(detalle.Error!, detalle.ErrorType);
        if (tipo.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            var ruta = await ValidarRutaDeHoyAsync(envio, request.ChoferInternoId!.Value, null, cancellationToken);
            if (ruta.IsFailure) return Result<int>.Failure(ruta.Error!, ruta.ErrorType);
        }

        var fecha = DateTime.UtcNow;
        var transporte = new Transporte { EnvioId = request.EnvioId, TipoTransporteId = tipo.TipoTransporteId, Observaciones = NormalizarOpcional(request.Observaciones), FechaCreacion = fecha, UsuarioCreacionId = usuarioId };
        db.Transportes.Add(transporte);
        if (tipo.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            var chofer = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == request.ChoferInternoId, cancellationToken);
            transporte.Interno = new TransporteInterno { ChoferInternoId = chofer.ChoferInternoId, NombreChoferAlMomento = chofer.NombreCompleto, NumeroEmpleadoAlMomento = chofer.NumeroEmpleado };
        }
        else
        {
            transporte.Privado = new TransportePrivado { NombreResponsable = request.NombreResponsable!.Trim(), Parentesco = request.Parentesco!.Trim(), TipoDocumento = request.TipoDocumento ?? TipoDocumentoEnum.Cedula, DocumentoResponsable = FormatosDocumento.Normalizar(request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable!), PlacaVehiculo = NormalizarMayuscula(request.PlacaVehiculo)! };
        }
        MarcarEnvioModificado(envio, usuarioId);
        // Asignar el chofer ya no saca el envío a ruta. Con la custodia por chofer, Transportación
        // se lo entrega con el QR (EntregaChoferService) y sale cuando el chofer confirma los equipos.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<int>.Success(transporte.TransporteId);
    }

    /// <summary>
    /// "Recepción del chofer": lo entregado a un chofer que todavía no confirmó con el QR, sea
    /// la filial en la ida, Transportación en la vuelta o un cambio de chofer. El chofer es el de
    /// la asignación: en un cambio, el transporte todavía nombra al anterior.
    /// </summary>
    /// <remarks>
    /// Antes listaba ENTREGADO_TRANSPORTACION, el flujo anterior, que Transportación confirmaba
    /// por el chofer. Se retiró en la Fase 7 (20261106_CustodiaChofer_EnviosEnCurso.sql): ahora
    /// confirma el chofer, o Transportación en su nombre con la confirmación manual.
    /// </remarks>
    public async Task<Result<PaginaResponse<BandejaTransportacionResponse>>> ListarPendientesDeCustodiaAsync(
        ParametrosPaginaSimple request, CancellationToken cancellationToken = default)
    {
        var envios = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken);
        var pagina = await db.AsignacionesChofer.AsNoTracking()
            .Where(a => a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                        && a.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer
                        && envios.Any(e => e.EnvioId == a.EnvioId))
            .OrderBy(a => a.FechaEntrega).ThenBy(a => a.AsignacionChoferId)
            .PaginarAsync(request, a => new BandejaTransportacionResponse(
                a.EnvioId,
                a.TransporteId,
                a.Envio.NumeroEnvio,
                a.Transporte.TipoTransporte.Nombre,
                a.ChoferInterno.NombreCompleto,
                a.ChoferInterno.NumeroEmpleado,
                a.Envio.UbicacionOrigen.Nombre,
                a.Envio.UbicacionDestino.Nombre,
                a.FechaEntrega), cancellationToken);
        return Result<PaginaResponse<BandejaTransportacionResponse>>.Success(pagina);
    }

    public async Task<Result<TransporteResponse>> ObtenerPorEnvioAsync(int envioId, CancellationToken cancellationToken = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<TransporteResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);
        var x = await db.Transportes.AsNoTracking().Include(t => t.TipoTransporte).Include(t => t.Interno).Include(t => t.Privado).FirstOrDefaultAsync(t => t.EnvioId == envioId, cancellationToken);
        return x is null ? Result<TransporteResponse>.Failure("El transporte no existe.", ErrorType.NotFound) : Result<TransporteResponse>.Success(Mapear(x));
    }

    public async Task<Result> ActualizarAsync(ActualizarTransporteRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await actualizarValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var transporte = await db.Transportes.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio).Include(x => x.Interno).Include(x => x.Privado).FirstOrDefaultAsync(x => x.TransporteId == request.TransporteId, cancellationToken);
        if (transporte is null) return Result.Failure("El transporte no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(transporte.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (!PuedeModificarTransporte(transporte.Envio.EstadoEnvio.Codigo)) return Result.Failure("El envío ya salió a ruta y no admite cambios en el transporte.", ErrorType.Conflict);
        // El tipo que el envío ya tiene se acepta aunque lo hayan desactivado (p. ej. transporte privado
        // apagado desde Configuración): apagarlo no puede trabar a quien ya lo usaba.
        var tipo = await db.TiposTransporte.FirstOrDefaultAsync(x => x.TipoTransporteId == request.TipoTransporteId && (x.Activo || x.TipoTransporteId == transporte.TipoTransporteId), cancellationToken);
        if (tipo is null) return Result.Failure("El tipo de transporte no existe o está inactivo.", ErrorType.Validation);
        if (tipo.Estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia && transporte.Envio.Direccion != DireccionEnvioEnum.HaciaTecnologia) return Result.Failure("Los envíos de Tecnología a filial solo utilizan transporte interno.", ErrorType.Validation);
        if (transporte.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoATransportacion && tipo.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional) return Result.Failure(SoloInternoFlujoAnterior, ErrorType.Validation);
        var detalle = await ValidarDetalleAsync(tipo.Estrategia, request.ChoferInternoId, request.NombreResponsable, request.Parentesco, transporte.Privado?.Parentesco, request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable, request.PlacaVehiculo, cancellationToken);
        if (detalle.IsFailure) return detalle;
        if (transporte.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer)
            return await CambiarChoferEntregadoAsync(transporte, tipo, request, usuarioId, cancellationToken);
        if (tipo.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            var ruta = await ValidarRutaDeHoyAsync(transporte.Envio, request.ChoferInternoId!.Value, transporte.Interno?.ChoferInternoId, cancellationToken);
            if (ruta.IsFailure) return ruta;
        }
        if (transporte.Interno is not null) db.TransportesInternos.Remove(transporte.Interno);
        if (transporte.Privado is not null) db.TransportesPrivados.Remove(transporte.Privado);
        transporte.TipoTransporteId = tipo.TipoTransporteId; transporte.Observaciones = NormalizarOpcional(request.Observaciones); transporte.FechaModificacion = DateTime.UtcNow; transporte.UsuarioModificacionId = usuarioId;
        if (tipo.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            var chofer = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == request.ChoferInternoId, cancellationToken);
            transporte.Interno = new TransporteInterno { ChoferInternoId = chofer.ChoferInternoId, NombreChoferAlMomento = chofer.NombreCompleto, NumeroEmpleadoAlMomento = chofer.NumeroEmpleado };
        }
        else transporte.Privado = new TransportePrivado { NombreResponsable = request.NombreResponsable!.Trim(), Parentesco = request.Parentesco!.Trim(), TipoDocumento = request.TipoDocumento ?? TipoDocumentoEnum.Cedula, DocumentoResponsable = FormatosDocumento.Normalizar(request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable!), PlacaVehiculo = NormalizarMayuscula(request.PlacaVehiculo)! };
        await unitOfWork.SaveChangesAsync(cancellationToken); return Result.Success();
    }

    /// <summary>
    /// El envío ya se entregó al chofer y espera su confirmación, pero llegó otro chofer. Se puede
    /// cambiar, y el QR anterior deja de servir: la asignación vieja queda reemplazada y nace una
    /// nueva con otro token, desde el mismo estado de origen.
    /// </summary>
    /// <remarks>
    /// Todo el trabajo va dentro del bloque que la estrategia de reintentos puede repetir, y cada
    /// intento parte de cero leyendo la base: así un reintento no arrastra cambios a medias del
    /// intento anterior. Si el commit sí llegó pero la respuesta se perdió, el reintento encuentra
    /// el chofer ya cambiado y no hace nada.
    /// </remarks>
    private async Task<Result> CambiarChoferEntregadoAsync(
        Transporte transporte, TipoTransporte tipo, ActualizarTransporteRequest request, Guid usuarioId, CancellationToken ct)
    {
        // En la vuelta el envío está en Transportación: la filial de destino lo ve, pero no cambia
        // al chofer a quien Transportación le está mostrando el QR.
        if (transporte.Envio.Direccion == DireccionEnvioEnum.HaciaFilial
            && await alcance.ResolverPerfilAsync(ct) == PerfilAlcance.Filial)
            return Result.Failure("En la vuelta, el chofer lo cambia Transportación.", ErrorType.Forbidden);
        if (tipo.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional || transporte.Interno is null)
            return Result.Failure("El envío ya fue entregado a un chofer interno. Para cambiar el tipo de transporte, el chofer debe rechazar la entrega primero.", ErrorType.Conflict);

        var perfil = await alcance.ResolverPerfilAsync(ct);
        var transporteId = transporte.TransporteId;
        var nuevoId = request.ChoferInternoId!.Value;
        var observaciones = NormalizarOpcional(request.Observaciones);
        const string CambioDurante = "El envío cambió mientras se guardaba (quizá el chofer acaba de confirmar). Actualice e intente de nuevo.";
        Result resultado = Result.Success();
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                resultado = Result.Success();
                var fecha = DateTime.UtcNow;
                var t = await db.Transportes.Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio).Include(x => x.Interno)
                    .SingleAsync(x => x.TransporteId == transporteId, ct);
                if (t.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EntregadoAChofer || t.Interno is null)
                {
                    resultado = Result.Failure(CambioDurante, ErrorType.Conflict);
                    return;
                }
                t.Observaciones = observaciones;
                t.FechaModificacion = fecha;
                t.UsuarioModificacionId = usuarioId;
                var interno = t.Interno;
                var anterior = await db.AsignacionesChofer.Include(x => x.ChoferInterno)
                    .FirstOrDefaultAsync(x => x.EnvioId == t.EnvioId && x.Activa, ct);
                // En un cambio de chofer en ruta el envío lo sigue teniendo el chofer original: el
                // transporte pasa al nuevo cuando confirme, y si no lo recibe, vuelve al original.
                var enRuta = anterior?.EntregadoPorChoferInternoId;
                // El cambio en ruta lo decidió Transportación: la filial de origen alcanza el envío de
                // ida, pero no redirige a quién se le pasa.
                if (enRuta is not null && perfil == PerfilAlcance.Filial)
                {
                    resultado = Result.Failure("El cambio de chofer en el camino lo decide Transportación.", ErrorType.Forbidden);
                    return;
                }
                if (enRuta == nuevoId)
                {
                    resultado = Result.Failure("Ese es el chofer que ya tiene el envío. Elija otro chofer.", ErrorType.Validation);
                    return;
                }
                // El que espera confirmar ya es ese chofer (o un reintento que ya se guardó): nada que cambiar.
                var actualId = anterior?.ChoferInternoId ?? interno.ChoferInternoId;
                if (actualId == nuevoId)
                {
                    await db.SaveChangesAsync(ct);
                    return;
                }
                // Dentro de la transacción y antes de reemplazar la asignación (tipo ya es institucional).
                var ruta = await ValidarRutaDeHoyAsync(t.Envio, nuevoId, actualId, ct);
                if (ruta.IsFailure)
                {
                    resultado = ruta;
                    return;
                }

                var nuevo = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == nuevoId, ct);
                if (nuevo.UsuarioId == usuarioId)
                {
                    resultado = Result.Failure(EntregasAChofer.EntregaASiMismo(nuevo.NombreCompleto), ErrorType.Conflict);
                    return;
                }
                // En el camino no hay quien muestre el QR ni confirme por él: como en "Cambiar chofer".
                if (enRuta is not null && nuevo.UsuarioId is null)
                {
                    resultado = Result.Failure($"{nuevo.NombreCompleto} no tiene usuario vinculado: no podría confirmar en el camino. Vincúlelo o elija otro chofer.", ErrorType.Validation);
                    return;
                }
                if (enRuta is null)
                {
                    interno.ChoferInternoId = nuevo.ChoferInternoId;
                    interno.ChoferInterno = nuevo;
                    interno.NombreChoferAlMomento = nuevo.NombreCompleto;
                    interno.NumeroEmpleadoAlMomento = nuevo.NumeroEmpleado;
                    interno.FechaEntregaTransportacion = fecha;
                }

                // La vieja tiene que quedar inactiva en la base antes de insertar la nueva: el índice
                // único "una activa por envío" se comprueba fila por fila.
                if (anterior is not null)
                {
                    EntregasAChofer.Reemplazar(anterior, fecha, $"Cambio de chofer: lo recibe {nuevo.NombreCompleto}.");
                    await db.SaveChangesAsync(ct);
                }
                var origen = anterior?.EstadoOrigenId ?? await EstadoOrigenSegunDireccionAsync(t.Envio, ct);
                var asignacion = await new EntregasAChofer(db).CrearAsync(t.Envio, t, nuevo, origen, usuarioId, fecha, ct, enRuta);
                asignacion.IncidenciaId = anterior?.IncidenciaId;
                new RegistroCustodia(db).Registrar(t.EnvioId,
                        enRuta is null ? TiposEventoCustodia.EntregaAChofer : TiposEventoCustodia.Transbordo, usuarioId, fecha,
                        choferId: nuevo.ChoferInternoId,
                        observaciones: $"Cambio de chofer: reemplaza a {anterior?.ChoferInterno.NombreCompleto ?? "el chofer anterior"}.")
                    .Asignacion = asignacion;
                await db.SaveChangesAsync(ct);
            }, ct);
        }
        catch (DbUpdateException)
        {
            // Incluye la concurrencia: el chofer confirmó o rechazó mientras se cambiaba.
            db.ChangeTracker.Clear();
            return Result.Failure(CambioDurante, ErrorType.Conflict);
        }
        return resultado;
    }

    /// <summary>
    /// A dónde vuelve el envío si se rechaza, cuando no hay asignación previa de la que tomarlo:
    /// a quien lo entrega en cada dirección.
    /// </summary>
    private async Task<int> EstadoOrigenSegunDireccionAsync(Envio envio, CancellationToken ct)
    {
        var codigo = envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
            ? EstadoEnvioCodigos.EnFilial
            : EstadoEnvioCodigos.EnTransportacion;
        return await db.EstadosEnvio.Where(x => x.Codigo == codigo).Select(x => x.EstadoEnvioId).SingleAsync(ct);
    }

    /// <summary>
    /// Con PLAN_DIARIO_REQUERIDO encendido, la filial solo pone en un envío hacia Tecnología un chofer
    /// que tiene a esa filial en su ruta de hoy (activo, plan con vehículo, sin terminar). Solo cuando
    /// el chofer cambia: un envío que ya tenía un chofer fuera de ruta se sigue editando. Global,
    /// Transportación y Tecnología no tienen esta regla. Quien llama ya comprobó que la estrategia es
    /// la institucional.
    /// </summary>
    private async Task<Result> ValidarRutaDeHoyAsync(Envio envio, int choferNuevoId, int? choferActualId, CancellationToken ct)
    {
        if (choferNuevoId == choferActualId || envio.Direccion != DireccionEnvioEnum.HaciaTecnologia)
            return Result.Success();
        if (!await RutaDelDia.RequeridoAsync(db, ct) || await alcance.ResolverPerfilAsync(ct) != PerfilAlcance.Filial)
            return Result.Success();
        if (await RutaDelDia.ChoferesDeFilial(db, DiaRd.De(DateTime.UtcNow), envio.UbicacionOrigenId)
                .AnyAsync(c => c.ChoferInternoId == choferNuevoId, ct))
            return Result.Success();

        var chofer = await db.ChoferesInternos.AsNoTracking()
            .Where(c => c.ChoferInternoId == choferNuevoId).Select(c => c.NombreCompleto).FirstOrDefaultAsync(ct);
        var filial = await db.Ubicaciones.AsNoTracking()
            .Where(u => u.UbicacionId == envio.UbicacionOrigenId).Select(u => u.Nombre).FirstOrDefaultAsync(ct);
        return Result.Failure(
            $"{chofer} no tiene a {filial} en su ruta de hoy. Elija uno de los choferes de hoy o solicite un viaje de emergencia.",
            ErrorType.Validation);
    }

    /// <param name="parentescoActual">
    /// El que el transporte ya tiene guardado (null al crear). Se acepta aunque lo hayan desactivado
    /// o renombrado en Configuración: el envío guarda el texto, y cambiar el catálogo no puede
    /// trabar la edición de lo que ya estaba registrado.
    /// </param>
    private async Task<Result> ValidarDetalleAsync(EstrategiaTransporteEnum estrategia, int? choferId, string? nombre, string? parentesco, string? parentescoActual, TipoDocumentoEnum tipoDocumento, string? documento, string? placa, CancellationToken ct)
    {
        if (estrategia == EstrategiaTransporteEnum.TransportacionInstitucional)
        {
            if (choferId is null || !await db.ChoferesInternos.AnyAsync(x => x.ChoferInternoId == choferId && x.Activo, ct)) return Result.Failure("Debe seleccionar un chofer interno activo.", ErrorType.Validation);
            if (!string.IsNullOrWhiteSpace(nombre) || !string.IsNullOrWhiteSpace(parentesco) || !string.IsNullOrWhiteSpace(documento) || !string.IsNullOrWhiteSpace(placa)) return Result.Failure("Un transporte interno no admite datos del transporte privado.", ErrorType.Validation);
        }
        else
        {
            if (choferId is not null) return Result.Failure("Un transporte privado no admite chofer interno.", ErrorType.Validation);
            if (string.IsNullOrWhiteSpace(nombre) || string.IsNullOrWhiteSpace(parentesco) || !FormatosDocumento.EsValido(tipoDocumento, documento) || string.IsNullOrWhiteSpace(placa)) return Result.Failure("Nombre, parentesco, documento y placa son obligatorios para el transporte privado, y el documento debe cuadrar con su tipo.", ErrorType.Validation);
            var elegido = parentesco.Trim();
            if (elegido != parentescoActual && !await db.Parentescos.AnyAsync(x => x.Nombre == elegido && x.Activo, ct))
                return Result.Failure("Seleccione un parentesco de la lista.", ErrorType.Validation);
        }
        return Result.Success();
    }

    private static TransporteResponse Mapear(Transporte x) => new(x.TransporteId, x.EnvioId, x.TipoTransporteId, x.TipoTransporte.Codigo, x.TipoTransporte.Nombre, x.TipoTransporte.Estrategia, x.Interno?.ChoferInternoId, x.Interno?.NombreChoferAlMomento, x.Interno?.NumeroEmpleadoAlMomento, x.Privado?.NombreResponsable, x.Privado?.Parentesco, x.Privado?.TipoDocumento, x.Privado is null ? null : Enmascarar(x.Privado.DocumentoResponsable), x.Privado?.PlacaVehiculo, x.Interno?.FechaEntregaTransportacion ?? x.Privado?.FechaEntrega, x.Observaciones, x.Interno?.EntregaConfirmada ?? false, x.Interno?.FechaConfirmacionEntrega, x.Interno?.UsuarioConfirmacionId);
    /// <summary>
    /// Estados en los que todavía se puede asignar transporte. EN_TRANSPORTACION es el envío
    /// que Tecnología ya despachó y espera chofer: es el estado que lista la pantalla de
    /// asignación, y dejarlo fuera hacía que cada asignación fallara con "ya fue despachado".
    /// </summary>
    /// <remarks>
    /// ENTREGADO_TRANSPORTACION es el flujo anterior: un envío que quedó ahí sin chofer necesita
    /// su transporte interno para que el script de la Fase 7 lo pase a la custodia por chofer.
    /// </remarks>
    private static bool PuedeAsignarTransporte(string codigo) =>
        codigo is EstadoEnvioCodigos.EnFilial
            or EstadoEnvioCodigos.EntregadoATransportacion
            or EstadoEnvioCodigos.EnPreparacionTecnologia
            or EstadoEnvioCodigos.DespachadoPorTecnologia
            or EstadoEnvioCodigos.EnTransportacion;

    /// <summary>
    /// Se modifica donde se puede asignar y, además, mientras el envío espera que el chofer lo
    /// confirme: si llega otro chofer, se cambia. Desde que el chofer confirma, ya salió a ruta.
    /// </summary>
    private static bool PuedeModificarTransporte(string codigo) =>
        PuedeAsignarTransporte(codigo) || codigo == EstadoEnvioCodigos.EntregadoAChofer;
    private const string SoloInternoFlujoAnterior = "Un envío del flujo de entrega anterior solo admite transporte interno con chofer.";
    private static string? NormalizarOpcional(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    private static string? NormalizarMayuscula(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim().ToUpperInvariant();
    /// <summary>Solo los últimos cuatro. Un pasaporte corto no debe quedar casi entero a la vista.</summary>
    private static string Enmascarar(string documento) =>
        documento.Length <= 4 ? new string(char.Parse("*"), documento.Length) : new string(char.Parse("*"), documento.Length - 4) + documento[^4..];
    private static void MarcarEnvioModificado(Envio envio, Guid usuarioId) { envio.FechaModificacion = DateTime.UtcNow; envio.UsuarioModificacionId = usuarioId; }
}
