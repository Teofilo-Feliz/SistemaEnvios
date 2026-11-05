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
        var detalle = await ValidarDetalleAsync(tipo.Estrategia, request.ChoferInternoId, request.NombreResponsable, request.Parentesco, request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable, request.PlacaVehiculo, cancellationToken);
        if (detalle.IsFailure) return Result<int>.Failure(detalle.Error!, detalle.ErrorType);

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
    /// Las dos bandejas salen de la misma consulta con distinto corte, y ambas filtran en la
    /// base. Antes la pantalla paginaba envíos y descartaba después en el navegador: el total
    /// mentía y una página de diez podía mostrar dos filas.
    /// </summary>
    /// <remarks>
    /// Solo ENTREGADO_TRANSPORTACION: los envíos que se entregaron con el flujo anterior y que
    /// Transportación confirma por el chofer. Los de ENTREGADO_CHOFER los confirma el propio
    /// chofer con el QR; la confirmación manual en su nombre llega con las contingencias.
    /// </remarks>
    public Task<Result<PaginaResponse<BandejaTransportacionResponse>>> ListarPendientesDeCustodiaAsync(
        ParametrosPaginaSimple request, CancellationToken cancellationToken = default) =>
        BandejaAsync(request, [EstadoEnvioCodigos.EntregadoATransportacion], confirmada: false, cancellationToken);

    public Task<Result<PaginaResponse<BandejaTransportacionResponse>>> ListarPendientesDeLlegadaAsync(
        ParametrosPaginaSimple request, CancellationToken cancellationToken = default) =>
        BandejaAsync(request, [EstadoEnvioCodigos.EnTransito], confirmada: true, cancellationToken);

    private async Task<Result<PaginaResponse<BandejaTransportacionResponse>>> BandejaAsync(
        ParametrosPaginaSimple request, string[] codigosEstado, bool confirmada, CancellationToken cancellationToken)
    {
        var envios = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken);

        // Solo transporte institucional: el privado va directo a Tecnología y Transportación
        // nunca lo custodia.
        var query = db.Transportes.AsNoTracking()
            .Where(x => x.Interno != null
                        && x.TipoTransporte.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional
                        && x.Interno.FechaEntregaTransportacion != null
                        && x.Interno.EntregaConfirmada == confirmada
                        && codigosEstado.Contains(x.Envio.EstadoEnvio.Codigo)
                        // Lo que tiene un chofer de la custodia nueva lo entrega él; no es de esta bandeja.
                        && !x.Envio.AsignacionesChofer.Any(a => a.Activa)
                        && envios.Any(e => e.EnvioId == x.EnvioId));

        var pagina = await query
            .OrderBy(x => x.Interno!.FechaEntregaTransportacion).ThenBy(x => x.TransporteId)
            .PaginarAsync(request, x => new BandejaTransportacionResponse(
                x.EnvioId,
                x.TransporteId,
                x.Envio.NumeroEnvio,
                x.TipoTransporte.Nombre,
                x.Interno!.NombreChoferAlMomento,
                x.Interno.NumeroEmpleadoAlMomento,
                x.Envio.UbicacionOrigen.Nombre,
                x.Envio.UbicacionDestino.Nombre,
                x.Interno.FechaEntregaTransportacion), cancellationToken);

        return Result<PaginaResponse<BandejaTransportacionResponse>>.Success(pagina);
    }

    public async Task<Result<TransporteResponse>> ObtenerPorEnvioAsync(int envioId, CancellationToken cancellationToken = default)
    {
        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<TransporteResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);
        var x = await db.Transportes.AsNoTracking().Include(t => t.TipoTransporte).Include(t => t.Interno).Include(t => t.Privado).FirstOrDefaultAsync(t => t.EnvioId == envioId, cancellationToken);
        return x is null ? Result<TransporteResponse>.Failure("El transporte no existe.", ErrorType.NotFound) : Result<TransporteResponse>.Success(Mapear(x));
    }

    public async Task<Result> ConfirmarAsync(int transporteId, CancellationToken cancellationToken = default)
    {
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var transporte = await db.Transportes.Include(x => x.TipoTransporte).Include(x => x.Interno).Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio).FirstOrDefaultAsync(x => x.TransporteId == transporteId, cancellationToken);
        if (transporte is null) return Result.Failure("El transporte no existe.", ErrorType.NotFound);
        var enAlcance = await alcance.VerificarAsync(transporte.EnvioId, cancellationToken);
        if (enAlcance.IsFailure) return enAlcance;
        if (transporte.TipoTransporte.Estrategia != EstrategiaTransporteEnum.TransportacionInstitucional || transporte.Interno is null) return Result.Failure("Los transportes privados no requieren confirmación de Transportación.", ErrorType.Conflict);
        var interno = transporte.Interno;
        if (interno.EntregaConfirmada) return Result.Failure("La entrega ya fue confirmada.", ErrorType.Conflict);
        // Transportación toma custodia y saca el envío a ruta en un solo paso: los dos estados
        // intermedios de confirmación ya no forman parte del flujo interno.
        if (interno.FechaEntregaTransportacion is null || transporte.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EntregadoATransportacion) return Result.Failure("El envío no fue entregado a Transportación.", ErrorType.Conflict);
        var transito = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.Codigo == EstadoEnvioCodigos.EnTransito && x.Activo, cancellationToken);
        if (transito is null) return Result.Failure("El estado En tránsito no está configurado.", ErrorType.Conflict);
        if (!await TransicionExiste(transporte.Envio.EstadoEnvioId, transito.EstadoEnvioId, cancellationToken)) return Result.Failure("La transición de entrega a tránsito no está configurada.", ErrorType.Conflict);
        var fecha = DateTime.UtcNow;
        interno.EntregaConfirmada = true; interno.FechaConfirmacionEntrega = fecha; interno.UsuarioConfirmacionId = usuarioId;
        transporte.Envio.EstadoEnvioId = transito.EstadoEnvioId; transporte.Envio.FechaModificacion = fecha; transporte.Envio.UsuarioModificacionId = usuarioId;
        AgregarHistorial(transporte.Envio, transito.EstadoEnvioId, usuarioId, fecha, "Transportación tomó custodia y puso el envío en tránsito.");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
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
        var tipo = await db.TiposTransporte.FirstOrDefaultAsync(x => x.TipoTransporteId == request.TipoTransporteId && x.Activo, cancellationToken);
        if (tipo is null) return Result.Failure("El tipo de transporte no existe o está inactivo.", ErrorType.Validation);
        if (tipo.Estrategia == EstrategiaTransporteEnum.EntregaDirectaTecnologia && transporte.Envio.Direccion != DireccionEnvioEnum.HaciaTecnologia) return Result.Failure("Los envíos de Tecnología a filial solo utilizan transporte interno.", ErrorType.Validation);
        var detalle = await ValidarDetalleAsync(tipo.Estrategia, request.ChoferInternoId, request.NombreResponsable, request.Parentesco, request.TipoDocumento ?? TipoDocumentoEnum.Cedula, request.DocumentoResponsable, request.PlacaVehiculo, cancellationToken);
        if (detalle.IsFailure) return detalle;
        if (transporte.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EntregadoAChofer)
            return await CambiarChoferEntregadoAsync(transporte, tipo, request, usuarioId, cancellationToken);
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
                if ((anterior?.ChoferInternoId ?? interno.ChoferInternoId) == nuevoId)
                {
                    await db.SaveChangesAsync(ct);
                    return;
                }

                var nuevo = await db.ChoferesInternos.SingleAsync(x => x.ChoferInternoId == nuevoId, ct);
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
                var asignacion = new EntregasAChofer(db).Crear(t.Envio, t, nuevo, origen, usuarioId, fecha, enRuta);
                asignacion.IncidenciaId = anterior?.IncidenciaId;
                new RegistroCustodia(db).Registrar(t.EnvioId, TiposEventoCustodia.EntregaAChofer, usuarioId, fecha,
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

    private async Task<Result> ValidarDetalleAsync(EstrategiaTransporteEnum estrategia, int? choferId, string? nombre, string? parentesco, TipoDocumentoEnum tipoDocumento, string? documento, string? placa, CancellationToken ct)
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
        }
        return Result.Success();
    }

    private Task<bool> TransicionExiste(int origen, int destino, CancellationToken ct) => db.TransicionesEstadoEnvio.AnyAsync(x => x.EstadoOrigenId == origen && x.EstadoDestinoId == destino && x.Activo, ct);
    private void AgregarHistorial(Envio envio, int estadoId, Guid usuario, DateTime fecha, string obs) => db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio { EnvioId = envio.EnvioId, EstadoEnvioId = estadoId, UbicacionId = envio.UbicacionOrigenId, UsuarioId = usuario, Fecha = fecha, Observaciones = obs, FechaCreacion = fecha, UsuarioCreacionId = usuario });
    private static TransporteResponse Mapear(Transporte x) => new(x.TransporteId, x.EnvioId, x.TipoTransporteId, x.TipoTransporte.Codigo, x.TipoTransporte.Nombre, x.TipoTransporte.Estrategia, x.Interno?.ChoferInternoId, x.Interno?.NombreChoferAlMomento, x.Interno?.NumeroEmpleadoAlMomento, x.Privado?.NombreResponsable, x.Privado?.Parentesco, x.Privado?.TipoDocumento, x.Privado is null ? null : Enmascarar(x.Privado.DocumentoResponsable), x.Privado?.PlacaVehiculo, x.Interno?.FechaEntregaTransportacion ?? x.Privado?.FechaEntrega, x.Observaciones, x.Interno?.EntregaConfirmada ?? false, x.Interno?.FechaConfirmacionEntrega, x.Interno?.UsuarioConfirmacionId);
    /// <summary>
    /// Estados en los que todavía se puede asignar transporte. EN_TRANSPORTACION es el envío
    /// que Tecnología ya despachó y espera chofer: es el estado que lista la pantalla de
    /// asignación, y dejarlo fuera hacía que cada asignación fallara con "ya fue despachado".
    /// </summary>
    private static bool PuedeAsignarTransporte(string codigo) =>
        codigo is EstadoEnvioCodigos.EnFilial
            or EstadoEnvioCodigos.EnPreparacionTecnologia
            or EstadoEnvioCodigos.DespachadoPorTecnologia
            or EstadoEnvioCodigos.EnTransportacion;

    /// <summary>
    /// Se modifica donde se puede asignar y, además, mientras el envío espera que el chofer lo
    /// confirme: si llega otro chofer, se cambia. Desde que el chofer confirma, ya salió a ruta.
    /// </summary>
    private static bool PuedeModificarTransporte(string codigo) =>
        PuedeAsignarTransporte(codigo) || codigo == EstadoEnvioCodigos.EntregadoAChofer;
    private static string? NormalizarOpcional(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    private static string? NormalizarMayuscula(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim().ToUpperInvariant();
    /// <summary>Solo los últimos cuatro. Un pasaporte corto no debe quedar casi entero a la vista.</summary>
    private static string Enmascarar(string documento) =>
        documento.Length <= 4 ? new string(char.Parse("*"), documento.Length) : new string(char.Parse("*"), documento.Length - 4) + documento[^4..];
    private static void MarcarEnvioModificado(Envio envio, Guid usuarioId) { envio.FechaModificacion = DateTime.UtcNow; envio.UsuarioModificacionId = usuarioId; }
}
