using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

/// <summary>
/// Plan del día de los choferes: con qué vehículo sale cada uno y qué filiales visita. Una fila por
/// chofer y día de RD; hoy y días futuros se editan, los pasados solo se consultan.
/// </summary>
public sealed class PlanDiaService(
    SistemaEnviosDbContext db, IUnitOfWork uow, IUserContext users, TimeProvider reloj, IAlcanceEnvios alcance, IReglasOperacion reglas)
    : IPlanDiaService
{
    /// <summary>Nombres de los índices únicos de PlanesDiaChofer (iguales en 20261208_PlanDelDia.sql).</summary>
    private const string IndiceVehiculoActivo = "UX_PlanesDiaChofer_VehiculoActivo";
    private const string IndiceFechaChofer = "UX_PlanesDiaChofer_Fecha_Chofer";

    /// <summary>Una sola solicitud de emergencia abierta por filial y día (igual en 20261208_ViajeEmergencia.sql).</summary>
    private const string IndiceSolicitudAbierta = "UX_SolicitudesViajeEmergencia_Abierta";
    private const int MaxMotivoEmergencia = 200;

    public async Task<Result<PlanDiaResponse>> ObtenerAsync(DateOnly? fecha, CancellationToken ct = default)
    {
        var hoy = DiaRd.Hoy(reloj);
        var dia = fecha ?? hoy;
        var filas = await FilasAsync(dia, null, ct);
        var solicitudes = await SolicitudesAbiertas(dia, null).ToListAsync(ct);
        return Result<PlanDiaResponse>.Success(new PlanDiaResponse(dia, hoy, dia >= hoy, filas, solicitudes));
    }

    /// <remarks>
    /// Orden: usuario, alcance de la ubicación, motivo, filial activa, chofer ya en su ruta de hoy,
    /// solicitud ya abierta hoy (éxito con esa, sin aviso nuevo). Funciona igual con
    /// PLAN_DIARIO_REQUERIDO apagado. La solicitud y su aviso se guardan juntos.
    /// </remarks>
    public async Task<Result<SolicitudViajeEmergenciaResponse>> SolicitarEmergenciaAsync(
        SolicitarViajeEmergenciaRequest request, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u)
            return Result<SolicitudViajeEmergenciaResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);

        var enAlcance = await alcance.VerificarUbicacionAsync(request.UbicacionId, ct);
        if (enAlcance.IsFailure)
            return Result<SolicitudViajeEmergenciaResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var motivo = request.Motivo?.Trim() ?? "";
        var min = await reglas.MinCaracteresMotivoAsync(ct);
        if (motivo.Length < min || motivo.Length > MaxMotivoEmergencia)
            return Result<SolicitudViajeEmergenciaResponse>.Failure(
                $"El motivo debe tener entre {min} y {MaxMotivoEmergencia} caracteres.", ErrorType.Validation);

        var filial = await db.Ubicaciones.AsNoTracking()
            .Where(x => x.UbicacionId == request.UbicacionId && x.Tipo == TipoUbicacionEnum.Filial && x.Activo)
            .Select(x => x.Nombre)
            .FirstOrDefaultAsync(ct);
        if (filial is null)
            return Result<SolicitudViajeEmergenciaResponse>.Failure(
                "Solo una filial activa puede pedir un viaje de emergencia.", ErrorType.Validation);

        var hoy = DiaRd.Hoy(reloj);
        if (await RutaDelDia.ChoferesDeFilial(db, hoy, request.UbicacionId).AnyAsync(ct))
            return Result<SolicitudViajeEmergenciaResponse>.Failure(
                "Hoy ya hay chofer programado para tu filial.", ErrorType.Conflict);

        // InMemory no aplica el índice filtrado: se comprueba aquí; el índice cubre la carrera.
        var existente = await SolicitudesAbiertas(hoy, request.UbicacionId).FirstOrDefaultAsync(ct);
        if (existente is not null)
            return Result<SolicitudViajeEmergenciaResponse>.Success(existente with { YaExistia = true });

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var solicitud = new SolicitudViajeEmergencia
        {
            Fecha = hoy, UbicacionId = request.UbicacionId, Motivo = motivo,
            SolicitadoPorUsuarioId = u, FechaSolicitud = ahora
        };
        db.SolicitudesViajeEmergencia.Add(solicitud);
        db.Notificaciones.Add(AvisosDeCustodia.ViajeEmergencia(solicitud, filial, ahora));
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Menciona(ex, IndiceSolicitudAbierta))
        {
            // Otra pantalla de la misma filial la pidió entre la comprobación y el guardado.
            db.ChangeTracker.Clear();
            var ganadora = await SolicitudesAbiertas(hoy, request.UbicacionId).FirstOrDefaultAsync(ct);
            if (ganadora is null) throw;
            return Result<SolicitudViajeEmergenciaResponse>.Success(ganadora with { YaExistia = true });
        }

        return Result<SolicitudViajeEmergenciaResponse>.Success(new SolicitudViajeEmergenciaResponse(
            solicitud.SolicitudViajeEmergenciaId, hoy, request.UbicacionId, filial, motivo, ahora, false, false));
    }

    /// <summary>Las solicitudes sin atender de ese día (de una filial o de todas), por hora en que se pidieron.</summary>
    private IQueryable<SolicitudViajeEmergenciaResponse> SolicitudesAbiertas(DateOnly dia, int? ubicacionId) =>
        db.SolicitudesViajeEmergencia.AsNoTracking()
            .Where(s => s.Fecha == dia && !s.Atendida && (ubicacionId == null || s.UbicacionId == ubicacionId))
            .OrderBy(s => s.FechaSolicitud).ThenBy(s => s.SolicitudViajeEmergenciaId)
            .Select(s => new SolicitudViajeEmergenciaResponse(
                s.SolicitudViajeEmergenciaId, s.Fecha, s.UbicacionId, s.Ubicacion.Nombre,
                s.Motivo, s.FechaSolicitud, s.Atendida, false));

    /// <summary>
    /// Atiende los viajes de emergencia de hoy en el mismo guardado del plan. Solo si el plan es de
    /// hoy y queda vigente (con vehículo y sin terminar): cada parada <paramref name="nuevas"/> cuya
    /// filial tiene solicitud abierta hoy queda como emergencia, y la fila también si
    /// <paramref name="filaNueva"/> (se creó o se reabrió ahora). Esas solicitudes quedan atendidas
    /// y su aviso se cierra solo.
    /// </summary>
    private async Task AtenderEmergenciasAsync(
        PlanDiaChofer plan, IReadOnlyCollection<PlanDiaRuta> nuevas, bool filaNueva, DateTime ahora, CancellationToken ct)
    {
        if (plan.Fecha != DiaRd.Hoy(reloj) || plan.VehiculoId is null || plan.TerminoRuta || nuevas.Count == 0)
            return;

        var filiales = nuevas.Select(r => r.UbicacionId).ToList();
        var abiertas = await db.SolicitudesViajeEmergencia
            .Where(s => s.Fecha == plan.Fecha && !s.Atendida && filiales.Contains(s.UbicacionId))
            .ToListAsync(ct);
        // Las que otra fila de este mismo guardado ya atendió (al copiar varias) vienen del rastreo
        // con Atendida=true: una solicitud la atiende una sola fila.
        abiertas = abiertas.Where(s => !s.Atendida).ToList();
        if (abiertas.Count == 0) return;

        var conSolicitud = abiertas.Select(s => s.UbicacionId).ToHashSet();
        foreach (var parada in nuevas.Where(r => conSolicitud.Contains(r.UbicacionId)))
            parada.EsEmergencia = true;
        if (filaNueva) plan.EsEmergencia = true;
        foreach (var s in abiertas)
        {
            s.Atendida = true;
            s.FechaAtencion = ahora;
        }
    }

    /// <remarks>
    /// Las reglas van en este orden: día pasado, chofer, fila terminada, ruta sin vehículo,
    /// vehículo, filiales, vehículo con otro chofer. Las paradas que siguen en la ruta no se tocan
    /// (conservan quién y cuándo las agregó); solo se agregan las nuevas y se quitan las que ya no van.
    /// </remarks>
    public async Task<Result<FilaPlanDiaResponse>> GuardarFilaAsync(
        DateOnly fecha, int choferInternoId, GuardarPlanChoferRequest request, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u)
            return Result<FilaPlanDiaResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);

        if (fecha < DiaRd.Hoy(reloj))
            return Result<FilaPlanDiaResponse>.Failure("Los días pasados solo se consultan.", ErrorType.Validation);

        var chofer = await db.ChoferesInternos.AsNoTracking()
            .Where(c => c.ChoferInternoId == choferInternoId)
            .Select(c => new { c.NombreCompleto, c.Activo })
            .FirstOrDefaultAsync(ct);
        if (chofer is null || !chofer.Activo)
            return Result<FilaPlanDiaResponse>.Failure("El chofer no existe o está inactivo.", ErrorType.Validation);

        var plan = await db.PlanesDiaChofer.Include(p => p.Ruta)
            .FirstOrDefaultAsync(p => p.Fecha == fecha && p.ChoferInternoId == choferInternoId, ct);
        if (plan is { TerminoRuta: true })
            return Result<FilaPlanDiaResponse>.Failure(
                $"{chofer.NombreCompleto} ya terminó su ruta. Reábrala para cambiar su plan.", ErrorType.Conflict);

        var ubicaciones = (request.UbicacionIds ?? []).Distinct().ToList();
        if (ubicaciones.Count > 0 && request.VehiculoId is null)
            return Result<FilaPlanDiaResponse>.Failure("Para darle ruta, elija el vehículo con que sale.", ErrorType.Validation);

        string? placa = null;
        if (request.VehiculoId is int vehiculoId)
        {
            var vehiculo = await db.Vehiculos.AsNoTracking()
                .Where(v => v.VehiculoId == vehiculoId)
                .Select(v => new { v.Placa, v.Activo })
                .FirstOrDefaultAsync(ct);
            if (vehiculo is null || !vehiculo.Activo)
                return Result<FilaPlanDiaResponse>.Failure("El vehículo no existe o está inactivo.", ErrorType.Validation);
            placa = vehiculo.Placa;
        }

        if (ubicaciones.Count > 0)
        {
            var filiales = await db.Ubicaciones.AsNoTracking()
                .CountAsync(x => ubicaciones.Contains(x.UbicacionId) && x.Tipo == TipoUbicacionEnum.Filial && x.Activo, ct);
            if (filiales != ubicaciones.Count)
                return Result<FilaPlanDiaResponse>.Failure("Solo se agregan a la ruta filiales activas.", ErrorType.Validation);
        }

        if (request.VehiculoId is int conVehiculo)
        {
            // InMemory no aplica el índice filtrado: se comprueba aquí; el índice cubre la carrera.
            var otro = await RutaDelDia.Vigentes(db, fecha)
                .Where(p => p.VehiculoId == conVehiculo && p.ChoferInternoId != choferInternoId)
                .Select(p => p.ChoferInterno.NombreCompleto)
                .FirstOrDefaultAsync(ct);
            if (otro is not null)
                return Result<FilaPlanDiaResponse>.Failure(
                    $"El vehículo {placa} ya está asignado a {otro} ese día.", ErrorType.Conflict);
        }

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var filaNueva = plan is null;
        if (plan is null)
        {
            plan = new PlanDiaChofer
            {
                Fecha = fecha, ChoferInternoId = choferInternoId, FechaCreacion = ahora, UsuarioCreacionId = u
            };
            db.PlanesDiaChofer.Add(plan);
        }
        else
        {
            plan.FechaModificacion = ahora;
            plan.UsuarioModificacionId = u;
        }
        plan.VehiculoId = request.VehiculoId;

        db.PlanesDiaRuta.RemoveRange(plan.Ruta.Where(r => !ubicaciones.Contains(r.UbicacionId)).ToList());
        var yaEstan = plan.Ruta.Select(r => r.UbicacionId).ToHashSet();
        var nuevas = ubicaciones.Where(x => !yaEstan.Contains(x))
            .Select(ubicacionId => new PlanDiaRuta { UbicacionId = ubicacionId, FechaCreacion = ahora, UsuarioCreacionId = u })
            .ToList();
        foreach (var parada in nuevas)
            plan.Ruta.Add(parada);
        await AtenderEmergenciasAsync(plan, nuevas, filaNueva, ahora, ct);

        return await GuardarYLeerFilaAsync(fecha, choferInternoId, chofer.NombreCompleto, ct);
    }

    /// <remarks>
    /// Por cada fila de origen con vehículo, en este orden: el chofer ya tiene fila ese día, chofer
    /// inactivo, vehículo inactivo, vehículo ya con otro chofer no terminado ese día (contando los
    /// que se van copiando). Lo omitido se cuenta, no falla. Si ayer el vehículo pasó de un chofer
    /// a otro, se queda con quien lo tenía al final del día (las filas no terminadas van primero).
    /// La ruta se copia solo con filiales activas; nada sale terminado ni de emergencia, salvo que se
    /// copie a hoy una filial con viaje de emergencia abierto: esa la atiende (ver AtenderEmergenciasAsync).
    /// </remarks>
    public async Task<Result<CopiaPlanResponse>> CopiarDelDiaAnteriorAsync(DateOnly fecha, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u)
            return Result<CopiaPlanResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        if (fecha < DiaRd.Hoy(reloj))
            return Result<CopiaPlanResponse>.Failure("Los días pasados solo se consultan.", ErrorType.Validation);

        var origen = await db.PlanesDiaChofer.AsNoTracking()
            .Where(p => p.Fecha == fecha.AddDays(-1) && p.VehiculoId != null)
            .OrderBy(p => p.TerminoRuta).ThenBy(p => p.PlanDiaChoferId)
            .Select(p => new
            {
                p.ChoferInternoId,
                VehiculoId = p.VehiculoId!.Value,
                ChoferActivo = p.ChoferInterno.Activo,
                VehiculoActivo = p.Vehiculo!.Activo,
                Filiales = p.Ruta
                    .Where(r => r.Ubicacion.Activo && r.Ubicacion.Tipo == TipoUbicacionEnum.Filial)
                    .Select(r => r.UbicacionId).ToList()
            })
            .ToListAsync(ct);

        var conFila = (await db.PlanesDiaChofer.AsNoTracking()
            .Where(p => p.Fecha == fecha).Select(p => p.ChoferInternoId).ToListAsync(ct)).ToHashSet();
        var ocupados = (await RutaDelDia.Vigentes(db, fecha).AsNoTracking()
            .Select(p => p.VehiculoId!.Value).ToListAsync(ct)).ToHashSet();

        var ahora = reloj.GetUtcNow().UtcDateTime;
        int copiados = 0, omitidos = 0;
        foreach (var o in origen)
        {
            if (conFila.Contains(o.ChoferInternoId) || !o.ChoferActivo || !o.VehiculoActivo || ocupados.Contains(o.VehiculoId))
            {
                omitidos++;
                continue;
            }
            var plan = new PlanDiaChofer
            {
                Fecha = fecha, ChoferInternoId = o.ChoferInternoId, VehiculoId = o.VehiculoId,
                FechaCreacion = ahora, UsuarioCreacionId = u
            };
            foreach (var ubicacionId in o.Filiales)
                plan.Ruta.Add(new PlanDiaRuta { UbicacionId = ubicacionId, FechaCreacion = ahora, UsuarioCreacionId = u });
            db.PlanesDiaChofer.Add(plan);
            // Copiar a hoy también pone filiales en la ruta de hoy: atiende sus viajes de emergencia.
            await AtenderEmergenciasAsync(plan, plan.Ruta.ToList(), filaNueva: true, ahora, ct);
            conFila.Add(o.ChoferInternoId);
            ocupados.Add(o.VehiculoId);
            copiados++;
        }

        if (copiados > 0)
        {
            var conflicto = await GuardarAsync("El plan de ese día acaba de cambiar en otra pantalla. Actualice el plan.", ct);
            if (conflicto is not null) return Result<CopiaPlanResponse>.Failure(conflicto, ErrorType.Conflict);
        }
        return Result<CopiaPlanResponse>.Success(new CopiaPlanResponse(copiados, omitidos));
    }

    /// <remarks>Si ya terminó, éxito sin cambios (dos pantallas marcándolo a la vez).</remarks>
    public async Task<Result<FilaPlanDiaResponse>> TerminarRutaAsync(int choferInternoId, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u)
            return Result<FilaPlanDiaResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);

        var hoy = DiaRd.Hoy(reloj);
        var nombre = await NombreChoferAsync(choferInternoId, ct);
        if (nombre is null)
            return Result<FilaPlanDiaResponse>.Failure("El chofer no existe.", ErrorType.NotFound);

        var plan = await db.PlanesDiaChofer
            .FirstOrDefaultAsync(p => p.Fecha == hoy && p.ChoferInternoId == choferInternoId && p.VehiculoId != null, ct);
        if (plan is null)
            return Result<FilaPlanDiaResponse>.Failure($"{nombre} no tiene plan con vehículo hoy.", ErrorType.Validation);
        if (plan.TerminoRuta)
            return Result<FilaPlanDiaResponse>.Success((await FilasAsync(hoy, choferInternoId, ct)).Single());

        if (await ChoferesACargo.TieneAsync(db, choferInternoId, ct))
            return Result<FilaPlanDiaResponse>.Failure(
                $"{nombre} tiene envíos a su cargo. Para marcar que terminó su ruta, primero deben entregarse o pasarse a otro chofer.",
                ErrorType.Conflict);

        var ahora = reloj.GetUtcNow().UtcDateTime;
        plan.TerminoRuta = true;
        plan.FechaTerminoRuta = ahora;
        plan.FechaModificacion = ahora;
        plan.UsuarioModificacionId = u;
        return await GuardarYLeerFilaAsync(hoy, choferInternoId, nombre, ct);
    }

    /// <remarks>
    /// Orden: sin fila hoy, fila no terminada (éxito sin cambios), chofer inactivo, vehículo
    /// (el pedido o el mismo) inactivo, vehículo con otro chofer no terminado. La ruta no cambia;
    /// se edita después con <see cref="GuardarFilaAsync"/>.
    /// </remarks>
    public async Task<Result<FilaPlanDiaResponse>> ReabrirAsync(int choferInternoId, ReabrirRutaRequest request, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u)
            return Result<FilaPlanDiaResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);

        var hoy = DiaRd.Hoy(reloj);
        var chofer = await db.ChoferesInternos.AsNoTracking()
            .Where(c => c.ChoferInternoId == choferInternoId)
            .Select(c => new { c.NombreCompleto, c.Activo })
            .FirstOrDefaultAsync(ct);
        if (chofer is null)
            return Result<FilaPlanDiaResponse>.Failure("El chofer no existe.", ErrorType.NotFound);

        var plan = await db.PlanesDiaChofer.Include(p => p.Ruta)
            .FirstOrDefaultAsync(p => p.Fecha == hoy && p.ChoferInternoId == choferInternoId, ct);
        if (plan is null)
            return Result<FilaPlanDiaResponse>.Failure($"{chofer.NombreCompleto} no tiene plan hoy.", ErrorType.Validation);
        if (!plan.TerminoRuta)
            return Result<FilaPlanDiaResponse>.Success((await FilasAsync(hoy, choferInternoId, ct)).Single());
        if (!chofer.Activo)
            return Result<FilaPlanDiaResponse>.Failure("El chofer no existe o está inactivo.", ErrorType.Validation);

        var vehiculoId = request.VehiculoId ?? plan.VehiculoId;
        if (vehiculoId is int elegido)
        {
            var vehiculo = await db.Vehiculos.AsNoTracking()
                .Where(v => v.VehiculoId == elegido)
                .Select(v => new { v.Placa, v.Activo })
                .FirstOrDefaultAsync(ct);
            if (vehiculo is null || !vehiculo.Activo)
                return Result<FilaPlanDiaResponse>.Failure("El vehículo no existe o está inactivo.", ErrorType.Validation);

            var otro = await RutaDelDia.Vigentes(db, hoy)
                .Where(p => p.VehiculoId == elegido && p.ChoferInternoId != choferInternoId)
                .Select(p => p.ChoferInterno.NombreCompleto)
                .FirstOrDefaultAsync(ct);
            if (otro is not null)
                return Result<FilaPlanDiaResponse>.Failure(
                    $"El vehículo {vehiculo.Placa} ya lo tiene {otro} hoy. Elija otro vehículo libre.", ErrorType.Conflict);
        }

        var ahora = reloj.GetUtcNow().UtcDateTime;
        plan.TerminoRuta = false;
        plan.FechaTerminoRuta = null;
        plan.VehiculoId = vehiculoId;
        plan.FechaModificacion = ahora;
        plan.UsuarioModificacionId = u;
        // Terminada, su ruta no contaba para nadie: al reabrirla, todas sus paradas vuelven a la ruta
        // de hoy y cuentan como nuevas para los viajes de emergencia abiertos.
        await AtenderEmergenciasAsync(plan, plan.Ruta.ToList(), filaNueva: true, ahora, ct);
        return await GuardarYLeerFilaAsync(hoy, choferInternoId, chofer.NombreCompleto, ct);
    }

    private async Task<Result<FilaPlanDiaResponse>> GuardarYLeerFilaAsync(
        DateOnly fecha, int choferInternoId, string nombreChofer, CancellationToken ct)
    {
        var conflicto = await GuardarAsync($"El plan de {nombreChofer} acaba de cambiar en otra pantalla. Actualice el plan.", ct);
        if (conflicto is not null) return Result<FilaPlanDiaResponse>.Failure(conflicto, ErrorType.Conflict);
        var fila = (await FilasAsync(fecha, choferInternoId, ct)).Single();
        return Result<FilaPlanDiaResponse>.Success(fila);
    }

    /// <summary>
    /// Guarda y traduce a mensaje las carreras con otra pantalla; null si se guardó. Cualquier otro
    /// error de la base sigue su curso: no se disfraza de conflicto.
    /// </summary>
    private async Task<string?> GuardarAsync(string filaCambio, CancellationToken ct)
    {
        try
        {
            await uow.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException ex) when (Menciona(ex, IndiceVehiculoActivo))
        {
            // Otra pantalla le dio el mismo vehículo a otro chofer entre la comprobación y el guardado.
            db.ChangeTracker.Clear();
            return "Ese vehículo acaba de asignarse a otro chofer. Actualice el plan.";
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || Menciona(ex, IndiceFechaChofer))
        {
            // Otra pantalla creó o cambió la fila de este chofer al mismo tiempo.
            db.ChangeTracker.Clear();
            return filaCambio;
        }
    }

    private Task<string?> NombreChoferAsync(int choferInternoId, CancellationToken ct) =>
        db.ChoferesInternos.AsNoTracking()
            .Where(c => c.ChoferInternoId == choferInternoId)
            .Select(c => c.NombreCompleto)
            .FirstOrDefaultAsync(ct);

    public async Task<Result<IReadOnlyList<ChoferPlanHoyResponse>>> ChoferesHoyAsync(CancellationToken ct = default)
    {
        var hoy = DiaRd.Hoy(reloj);
        var items = await RutaDelDia.Vigentes(db, hoy).AsNoTracking()
            .OrderBy(p => p.ChoferInterno.NombreCompleto).ThenBy(p => p.ChoferInternoId)
            .Select(p => new { p.ChoferInternoId, p.Vehiculo!.Placa, p.Vehiculo.Marca, p.Vehiculo.Modelo })
            .ToListAsync(ct);
        return Result<IReadOnlyList<ChoferPlanHoyResponse>>.Success(
            items.Select(x => new ChoferPlanHoyResponse(x.ChoferInternoId, x.Placa, NombreVehiculo(x.Marca, x.Modelo))).ToList());
    }

    public async Task<Result<ChoferesDeRutaResponse>> ChoferesDeRutaAsync(int ubicacionId, CancellationToken ct = default)
    {
        var enAlcance = await alcance.VerificarUbicacionAsync(ubicacionId, ct);
        if (enAlcance.IsFailure)
            return Result<ChoferesDeRutaResponse>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var hoy = DiaRd.Hoy(reloj);
        var requerido = await RutaDelDia.RequeridoAsync(db, ct);
        var choferes = requerido
            ? RutaDelDia.ChoferesDeFilial(db, hoy, ubicacionId)
            : db.ChoferesInternos.Where(c => c.Activo);
        var items = await choferes.AsNoTracking()
            .OrderBy(c => c.NombreCompleto).ThenBy(c => c.ChoferInternoId)
            .Select(c => new ChoferInternoResponse(c.ChoferInternoId, c.NombreCompleto, c.NumeroEmpleado, c.Activo, c.UsuarioId, null))
            .ToListAsync(ct);
        var solicitud = await SolicitudesAbiertas(hoy, ubicacionId).FirstOrDefaultAsync(ct);
        return Result<ChoferesDeRutaResponse>.Success(new ChoferesDeRutaResponse(requerido, items, solicitud));
    }

    /// <summary>
    /// Filas del plan de un día: los choferes activos más los que tienen fila ese día (aunque ya no
    /// estén activos), por nombre; o solo la de un chofer.
    /// </summary>
    private async Task<List<FilaPlanDiaResponse>> FilasAsync(DateOnly dia, int? soloChofer, CancellationToken ct)
    {
        var planes = await db.PlanesDiaChofer.AsNoTracking()
            .Where(p => p.Fecha == dia && (soloChofer == null || p.ChoferInternoId == soloChofer))
            .Select(p => new
            {
                p.ChoferInternoId, p.VehiculoId,
                Placa = p.Vehiculo == null ? null : p.Vehiculo.Placa,
                Marca = p.Vehiculo == null ? null : p.Vehiculo.Marca,
                Modelo = p.Vehiculo == null ? null : p.Vehiculo.Modelo,
                p.TerminoRuta, p.FechaTerminoRuta, p.EsEmergencia,
                Ruta = p.Ruta.Select(r => new { r.UbicacionId, r.Ubicacion.Nombre, r.EsEmergencia }).ToList()
            })
            .ToListAsync(ct);
        var porChofer = planes.ToDictionary(p => p.ChoferInternoId);
        var conPlan = porChofer.Keys.ToList();

        var choferes = await db.ChoferesInternos.AsNoTracking()
            .Where(c => soloChofer == null ? c.Activo || conPlan.Contains(c.ChoferInternoId) : c.ChoferInternoId == soloChofer)
            .OrderBy(c => c.NombreCompleto).ThenBy(c => c.ChoferInternoId)
            .Select(c => new { c.ChoferInternoId, c.NombreCompleto, c.NumeroEmpleado, c.Activo })
            .ToListAsync(ct);

        return choferes.Select(c =>
        {
            var p = porChofer.GetValueOrDefault(c.ChoferInternoId);
            List<ParadaRutaResponse> ruta = p is null
                ? []
                : p.Ruta.OrderBy(r => r.Nombre).ThenBy(r => r.UbicacionId)
                    .Select(r => new ParadaRutaResponse(r.UbicacionId, r.Nombre, r.EsEmergencia)).ToList();
            return new FilaPlanDiaResponse(
                c.ChoferInternoId, c.NombreCompleto, c.NumeroEmpleado, c.Activo,
                p?.VehiculoId, p?.Placa, p?.VehiculoId is null ? null : NombreVehiculo(p.Marca!, p.Modelo!),
                ruta, p?.TerminoRuta ?? false, p?.FechaTerminoRuta, p?.EsEmergencia ?? false);
        }).ToList();
    }

    private static string NombreVehiculo(string marca, string modelo) => $"{marca} {modelo}";

    /// <summary>
    /// Se mira el nombre del índice en el mensaje de SQL Server (como EnvioEquipoService): 2601 dice
    /// que hubo duplicado, pero no en cuál índice.
    /// </summary>
    private static bool Menciona(DbUpdateException ex, string indice) =>
        (ex.InnerException?.Message ?? ex.Message).Contains(indice, StringComparison.OrdinalIgnoreCase);
}
