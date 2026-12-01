using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Asignar a filial (con su envío), Quitar de la filial y Descartar. Solo Tecnología, y solo con
/// el equipo físicamente en Tecnología y libre (<see cref="PresenciaEnTecnologia"/>): no se toca un
/// equipo que está en una filial, en camino o apartado en un envío.
/// </summary>
/// <remarks>
/// Quitar y Descartar: el cambio del equipo, el cierre de su caso, el historial y el pendiente
/// para GLPI van en un solo SaveChanges. Por eso el caso se cierra aquí y no con
/// <see cref="ICasoEquipoService.CerrarAsync"/>, que guarda por su cuenta. Asignar necesita dos
/// guardados y el del envío en medio, así que va en una transacción.
/// </remarks>
public sealed class InventarioEquipoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext userContext,
    IAlcanceEnvios alcance,
    ICasoEquipoService casos,
    IEnvioService envios) : IInventarioEquipoService
{
    private const int DetalleMaximo = 250;
    private const string SoloTecnologia = "Solo Tecnología quita equipos de una filial o los descarta.";

    private const string MotivoReasignacion = "Se reasigna a otra filial";

    public async Task<Result<EnvioResponse>> AsignarAsync(AsignarEquiposRequest r, CancellationToken ct)
    {
        // 1. Todo lo que se puede rechazar sin escribir nada.
        if (userContext.UserId is not Guid usuarioId)
            return Result<EnvioResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (!(await alcance.ResolverPerfilAsync(ct)).EsTecnologia())
            return Result<EnvioResponse>.Failure("Solo Tecnología asigna equipos a una filial.", ErrorType.Forbidden);

        var pedidos = r.Equipos ?? [];
        // Tope por asignación: MAX_EQUIPOS_POR_ASIGNACION (Configuración → Límites de operación).
        var maximo = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.MaxEquiposPorAsignacion,
            ParametrosSistemaPorOmision.MaxEquiposPorAsignacion, ct);
        if (pedidos.Count == 0 || pedidos.Count > maximo)
            return Result<EnvioResponse>.Failure($"Indique entre 1 y {maximo} equipos.", ErrorType.Validation);
        var ids = pedidos.Select(x => x.EquipoId).Distinct().ToArray();
        if (ids.Length != pedidos.Count)
            return Result<EnvioResponse>.Failure("Un mismo equipo no puede ir dos veces.", ErrorType.Validation);

        var motivo = string.IsNullOrWhiteSpace(r.Motivo) ? null : r.Motivo.Trim();
        if (motivo is not null && motivo.Length > DetalleMaximo)
            return Result<EnvioResponse>.Failure($"El motivo admite hasta {DetalleMaximo} caracteres.", ErrorType.Validation);

        var filial = await db.Ubicaciones.AsNoTracking().FirstOrDefaultAsync(x => x.UbicacionId == r.FilialId, ct);
        if (filial is null || !filial.Activo || filial.Tipo != TipoUbicacionEnum.Filial)
            return Result<EnvioResponse>.Failure("El destino tiene que ser una filial activa.", ErrorType.Validation);

        // Las reglas sobre los equipos (existen, activos, en Tecnología, un solo origen, motivo de
        // reasignación) NO se miran aquí: se deciden dentro de la transacción, con las mismas
        // entidades que se guardan. Mirarlas fuera abría una ventana en la que otro podía descartarlos
        // o quitarlos de su filial sin que nada lo notara.
        //
        // 1b a 4, todo o nada. Dentro de la estrategia de ejecución porque la conexión usa
        // reintentos (EnableRetryOnFailure) y con ellos una transacción abierta a mano no se
        // admite; por eso tampoco se usa IUnitOfWork.BeginTransactionAsync.
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // Todo lo que decide se lee de la base dentro de la transacción. Lo que el contexto ya
            // siguiera (de quien llama o de un intento anterior de la estrategia) puede estar viejo,
            // y una consulta con seguimiento devolvería esa copia en vez de la fila actual.
            db.ChangeTracker.Clear();

            await using var transaccion = await db.Database.BeginTransactionAsync(ct);
            var resultado = await AsignarEnTransaccionAsync(ids, pedidos, r.FilialId, motivo, usuarioId, ct);
            if (resultado.IsFailure)
            {
                await transaccion.RollbackAsync(ct);
                // Lo que quedó seguido (filial asignada, casos cerrados, el envío a medio armar) ya
                // no existe en la base: que no se cuele en el próximo guardado de este contexto.
                db.ChangeTracker.Clear();
                return resultado;
            }
            await transaccion.CommitAsync(ct);
            return resultado;
        });
    }

    private async Task<Result<EnvioResponse>> AsignarEnTransaccionAsync(
        int[] ids, IReadOnlyList<EquipoAAsignar> pedidos, int filialId, string? motivo, Guid usuarioId,
        CancellationToken ct)
    {
        // 1b. Las reglas sobre los equipos, con las entidades que se van a guardar: su RowVersion
        //     es la de esta lectura, así que si otro los cambia entre aquí y el guardado, conflicto.
        var equipos = await db.Equipos.Where(x => ids.Contains(x.EquipoId)).ToListAsync(ct);
        if (equipos.Count != ids.Length)
            return Result<EnvioResponse>.Failure("Uno de los equipos no existe.", ErrorType.NotFound);

        var dadoDeBaja = equipos.FirstOrDefault(x => x.EstadoInventario == EstadoInventarioEquipoEnum.DadoDeBaja);
        if (dadoDeBaja is not null)
            return Result<EnvioResponse>.Failure($"El equipo {Nombre(dadoDeBaja)} está descartado.", ErrorType.Conflict);

        var presente = await PresenciaEnTecnologia.VerificarAsync(db, ids, ct);
        if (presente.IsFailure) return Result<EnvioResponse>.Failure(presente.Error!, presente.ErrorType);

        // El envío sale de un solo origen.
        var origenes = equipos.Select(x => x.UbicacionActualId).Distinct().ToArray();
        if (origenes.Length != 1)
            return Result<EnvioResponse>.Failure(
                "Todos los equipos tienen que estar en la misma ubicación de Tecnología.", ErrorType.Validation);

        // Ya de otra filial: es una reasignación y tiene que decir por qué. Ya de esta filial: es
        // "enviar a su filial", se permite y no cambia la asignación ni deja historial.
        var reasignados = equipos.Where(x => x.UbicacionAsignadaId is not null && x.UbicacionAsignadaId != filialId).ToList();
        var aAsignar = equipos.Where(x => x.UbicacionAsignadaId != filialId).ToList();
        if (reasignados.Count > 0 && motivo is null)
            return Result<EnvioResponse>.Failure(
                $"El equipo {Nombre(reasignados[0])} ya es de otra filial: indique el motivo de la reasignación.",
                ErrorType.Validation);

        var ahora = DateTime.UtcNow;

        // 2. Los reasignados dejan su filial anterior (cierre del caso y "Quitar de la filial") y
        //    quedan asignados a la nueva. Se guarda ya: el envío comprueba los casos contra la base
        //    y tiene que ver cerrados los de la filial anterior.
        var abiertos = await casos.BuscarAbiertosAsync([.. reasignados.Select(x => x.EquipoId)], ct);
        var aperturaIds = abiertos.Values.Where(x => x is not null).Select(x => x!.EnvioEquipoAperturaId).ToArray();
        if (aperturaIds.Length > 0)
            foreach (var apertura in await db.EnvioEquipos.Where(x => aperturaIds.Contains(x.EnvioEquipoId)).ToListAsync(ct))
                MarcarCasoCerrado(apertura, $"Quitado de la filial: {MotivoReasignacion}", usuarioId, ahora);
        foreach (var equipo in reasignados)
            MovimientoInventario.Registrar(db, equipo, AccionInventarioEnum.QuitarDeFilial,
                equipo.UbicacionAsignadaId, null, $"{MotivoReasignacion}: {motivo}", null, null, usuarioId, ahora);

        foreach (var equipo in aAsignar)
            equipo.UbicacionAsignadaId = filialId;
        // Se tocan todos, también los que ya eran de esta filial: así el guardado comprueba la
        // RowVersion de cada uno y nadie lo cambia entre la lectura de arriba y este punto.
        foreach (var equipo in equipos)
        {
            equipo.FechaModificacion = ahora;
            equipo.UsuarioModificacionId = usuarioId;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<EnvioResponse>.Failure(
                "Uno de los equipos fue modificado o reservado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }

        // 3. El envío, con sus tickets. Su error se devuelve tal cual.
        var envio = await envios.CrearConEquiposAsync(new CrearEnvioConEquiposRequest
        {
            UbicacionOrigenId = origenes[0],
            UbicacionDestinoId = filialId,
            Observaciones = motivo is null ? "Asignación a la filial." : $"Asignación a la filial: {motivo}",
            Equipos = [.. pedidos.Select(x => new EquipoEnvioInicialRequest { EquipoId = x.EquipoId, NumeroTicket = x.NumeroTicket })]
        }, ct);
        if (envio.IsFailure) return envio;

        // 4. El historial de la asignación, ya con el envío que lleva los equipos.
        foreach (var equipo in aAsignar)
            MovimientoInventario.Registrar(db, equipo, AccionInventarioEnum.Asignacion,
                null, filialId, motivo, envio.Value!.EnvioId, null, usuarioId, ahora);
        await unitOfWork.SaveChangesAsync(ct);
        return envio;
    }

    private static string Nombre(Equipo equipo) => equipo.CodigoActivo ?? equipo.NumeroSerie ?? $"#{equipo.EquipoId}";

    /// <summary>Cierra el caso en el contexto, sin guardar: va en el guardado de quien llama.</summary>
    private async Task MarcarCasoCerradoAsync(
        int envioEquipoAperturaId, string motivoCierre, Guid usuarioId, DateTime ahora, CancellationToken ct) =>
        MarcarCasoCerrado(await db.EnvioEquipos.FirstAsync(x => x.EnvioEquipoId == envioEquipoAperturaId, ct),
            motivoCierre, usuarioId, ahora);

    private static void MarcarCasoCerrado(EnvioEquipo apertura, string motivoCierre, Guid usuarioId, DateTime ahora)
    {
        apertura.FechaCierreCaso = ahora;
        apertura.MotivoCierreCaso = motivoCierre;
        apertura.FechaModificacion = ahora;
        apertura.UsuarioModificacionId = usuarioId;
    }

    public async Task<Result> QuitarDeFilialAsync(int equipoId, RetirarEquipoRequest r, CancellationToken ct)
    {
        var motivo = ArmarMotivo(r, MotivosInventario.QuitarDeFilial);
        if (motivo.IsFailure) return Result.Failure(motivo.Error!, motivo.ErrorType);

        var preparado = await PrepararAsync(equipoId, ct);
        if (preparado.IsFailure) return Result.Failure(preparado.Error!, preparado.ErrorType);
        var (equipo, usuarioId) = preparado.Value;

        if (equipo.EstadoInventario == EstadoInventarioEquipoEnum.DadoDeBaja)
            return Result.Failure("El equipo está descartado.", ErrorType.Conflict);
        if (equipo.UbicacionAsignadaId is null)
            return Result.Failure("El equipo no está asignado a ninguna filial.", ErrorType.Conflict);

        return await AplicarAsync(equipo, usuarioId, AccionInventarioEnum.QuitarDeFilial, motivo.Value!,
            $"Quitado de la filial: {motivo.Value}", ct);
    }

    public async Task<Result> DarDeBajaAsync(int equipoId, RetirarEquipoRequest r, CancellationToken ct)
    {
        var motivo = ArmarMotivo(r, MotivosInventario.Baja);
        if (motivo.IsFailure) return Result.Failure(motivo.Error!, motivo.ErrorType);

        var preparado = await PrepararAsync(equipoId, ct);
        if (preparado.IsFailure) return Result.Failure(preparado.Error!, preparado.ErrorType);
        var (equipo, usuarioId) = preparado.Value;

        if (equipo.EstadoInventario == EstadoInventarioEquipoEnum.DadoDeBaja)
            return Result.Failure("El equipo ya está descartado.", ErrorType.Conflict);

        return await AplicarAsync(equipo, usuarioId, AccionInventarioEnum.Baja, motivo.Value!,
            $"Descartado: {motivo.Value}", ct);
    }

    public async Task<Result<PaginaResponse<AsignacionEquipoResponse>>> ListarAsignacionesAsync(
        int equipoId, ParametrosPaginaSimple p, CancellationToken ct)
    {
        // Mismo alcance que la ficha del equipo (EquipoService.ListarViajesAsync).
        var alcanzable = await (await alcance.FiltrarEquiposAsync(db.Equipos.AsNoTracking(), ct))
            .AnyAsync(x => x.EquipoId == equipoId, ct);
        if (!alcanzable)
            return await db.Equipos.AnyAsync(x => x.EquipoId == equipoId, ct)
                ? Result<PaginaResponse<AsignacionEquipoResponse>>.Failure("El equipo no pertenece a su filial.", ErrorType.Forbidden)
                : Result<PaginaResponse<AsignacionEquipoResponse>>.Failure("El equipo no existe.", ErrorType.NotFound);

        var pagina = await db.AsignacionesEquipo.AsNoTracking()
            .Where(x => x.EquipoId == equipoId)
            .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.AsignacionEquipoId)
            .PaginarAsync(p, x => new AsignacionEquipoResponse(
                x.Fecha,
                x.Accion,
                x.UbicacionAnterior == null ? null : x.UbicacionAnterior.Nombre,
                x.UbicacionNueva == null ? null : x.UbicacionNueva.Nombre,
                x.Motivo,
                x.Envio == null ? null : x.Envio.NumeroEnvio,
                db.UsuariosReferencia.Where(u => u.UsuarioExternoId == x.UsuarioId)
                    .Select(u => u.NombreCompleto).FirstOrDefault()), ct);

        return Result<PaginaResponse<AsignacionEquipoResponse>>.Success(pagina);
    }

    /// <summary>Motivo de la lista, más el detalle si lo hay: "Obsoleto: pantalla rota".</summary>
    private static Result<string> ArmarMotivo(RetirarEquipoRequest r, IReadOnlyList<string> permitidos)
    {
        var motivo = r.Motivo?.Trim();
        if (motivo is null || !permitidos.Contains(motivo))
            return Result<string>.Failure(
                $"Elija un motivo de la lista: {string.Join(", ", permitidos)}.", ErrorType.Validation);

        var detalle = string.IsNullOrWhiteSpace(r.Detalle) ? null : r.Detalle.Trim();
        if (motivo == MotivosInventario.Otro && detalle is null)
            return Result<string>.Failure("Con el motivo \"Otro\" hay que indicar el detalle.", ErrorType.Validation);
        if (detalle is not null && detalle.Length > DetalleMaximo)
            return Result<string>.Failure($"El detalle admite hasta {DetalleMaximo} caracteres.", ErrorType.Validation);

        return Result<string>.Success(detalle is null ? motivo : $"{motivo}: {detalle}");
    }

    private async Task<Result<(Equipo Equipo, Guid UsuarioId)>> PrepararAsync(int equipoId, CancellationToken ct)
    {
        if (userContext.UserId is not Guid usuarioId)
            return Result<(Equipo, Guid)>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        if (!(await alcance.ResolverPerfilAsync(ct)).EsTecnologia())
            return Result<(Equipo, Guid)>.Failure(SoloTecnologia, ErrorType.Forbidden);

        var equipo = await db.Equipos.FirstOrDefaultAsync(x => x.EquipoId == equipoId, ct);
        return equipo is null
            ? Result<(Equipo, Guid)>.Failure("El equipo no existe.", ErrorType.NotFound)
            : Result<(Equipo, Guid)>.Success((equipo, usuarioId));
    }

    private async Task<Result> AplicarAsync(
        Equipo equipo, Guid usuarioId, AccionInventarioEnum accion, string motivo, string motivoCierre,
        CancellationToken ct)
    {
        var presente = await PresenciaEnTecnologia.VerificarAsync(db, [equipo.EquipoId], ct);
        if (presente.IsFailure) return presente;

        var ahora = DateTime.UtcNow;

        var caso = await casos.BuscarAbiertoAsync(equipo.EquipoId, ct);
        if (caso is not null)
            await MarcarCasoCerradoAsync(caso.EnvioEquipoAperturaId, motivoCierre, usuarioId, ahora, ct);

        var anterior = equipo.UbicacionAsignadaId;
        equipo.UbicacionAsignadaId = null;
        if (accion == AccionInventarioEnum.Baja)
        {
            equipo.EstadoInventario = EstadoInventarioEquipoEnum.DadoDeBaja;
            equipo.FechaBaja = ahora;
            equipo.UsuarioBajaId = usuarioId;
        }
        equipo.FechaModificacion = ahora;
        equipo.UsuarioModificacionId = usuarioId;

        MovimientoInventario.Registrar(db, equipo, accion, anterior, null, motivo, null, null, usuarioId, ahora);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                "El equipo fue modificado o reservado por otra operación. Actualice los datos e intente nuevamente.",
                ErrorType.Conflict);
        }
        return Result.Success();
    }
}
