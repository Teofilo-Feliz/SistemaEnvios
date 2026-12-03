using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Transportes;
public sealed class CatalogoTransporteService(SistemaEnviosDbContext db, IUnitOfWork uow, IUserContext users, IAlcanceEnvios alcance, IVinculoChoferService vinculo) : ICatalogoTransporteService
{
    public async Task<Result<PaginaResponse<TipoTransporteResponse>>> ListarTiposAsync(ConsultarCatalogoRequest request,CancellationToken ct=default){var q=db.TiposTransporte.AsNoTracking();if(request.SoloActivos)q=q.Where(x=>x.Activo);if(!string.IsNullOrWhiteSpace(request.Search)){var t=request.Search.Trim();q=q.Where(x=>x.Nombre.Contains(t)||x.Codigo.Contains(t));}var p=await q.OrderBy(x=>x.Nombre).ThenBy(x=>x.TipoTransporteId).PaginarAsync(request,x=>new TipoTransporteResponse(x.TipoTransporteId,x.Codigo,x.Nombre,x.Estrategia,x.Activo),ct);return Result<PaginaResponse<TipoTransporteResponse>>.Success(p);}
    public async Task<Result<int>> CrearTipoAsync(GuardarTipoTransporteRequest r,CancellationToken ct=default){if(users.UserId is not Guid u)return Result<int>.Failure("Usuario no identificado.",ErrorType.Unauthorized);var v=ValidarTipo(r);if(v is not null)return Result<int>.Failure(v,ErrorType.Validation);var c=r.Codigo.Trim().ToUpperInvariant();if(await db.TiposTransporte.AnyAsync(x=>x.Codigo==c,ct))return Result<int>.Failure("El código ya existe.",ErrorType.Conflict);var x=new TipoTransporte{Codigo=c,Nombre=r.Nombre.Trim(),Estrategia=r.Estrategia,Activo=true,FechaCreacion=DateTime.UtcNow,UsuarioCreacionId=u};db.Add(x);await uow.SaveChangesAsync(ct);return Result<int>.Success(x.TipoTransporteId);}
    public async Task<Result> ActualizarTipoAsync(GuardarTipoTransporteRequest r,CancellationToken ct=default){if(users.UserId is not Guid u)return Result.Failure("Usuario no identificado.",ErrorType.Unauthorized);var x=await db.TiposTransporte.FindAsync([r.TipoTransporteId],ct);if(x is null)return Result.Failure("El tipo no existe.",ErrorType.NotFound);if(x.Estrategia!=r.Estrategia&&await db.Transportes.AnyAsync(t=>t.TipoTransporteId==x.TipoTransporteId,ct))return Result.Failure("No se puede cambiar la estrategia de un tipo utilizado.",ErrorType.Conflict);x.Nombre=r.Nombre.Trim();x.Estrategia=r.Estrategia;x.FechaModificacion=DateTime.UtcNow;x.UsuarioModificacionId=u;await uow.SaveChangesAsync(ct);return Result.Success();}
    public async Task<Result> CambiarTipoActivoAsync(int id,bool activo,CancellationToken ct=default)=>await CambiarActivoTipo(id,activo,ct);
    /// <remarks>
    /// El transporte privado es de Configuración: solo el perfil Global lo activa o desactiva, y queda
    /// en su historial venga el cambio de donde venga. Los demás tipos los gestiona Transportación.
    /// </remarks>
    private async Task<Result> CambiarActivoTipo(int id,bool activo,CancellationToken ct){if(users.UserId is not Guid u)return Result.Failure("Usuario no identificado.",ErrorType.Unauthorized);var x=await db.TiposTransporte.FindAsync([id],ct);if(x is null)return Result.Failure("El tipo no existe.",ErrorType.NotFound);
        if(x.Codigo==TiposTransporteCodigos.Privado)
        {
            if(await alcance.ResolverPerfilAsync(ct)!=PerfilAlcance.Global)return Result.Failure("El transporte privado se activa o desactiva en Configuración, y solo el perfil Global puede hacerlo.",ErrorType.Forbidden);
            if(x.Activo==activo)return Result.Success();
            ConfiguracionService.CambiarActivoPrivado(db,x,activo,u,DateTime.UtcNow);
            await uow.SaveChangesAsync(ct);return Result.Success();
        }
        x.Activo=activo;x.FechaModificacion=DateTime.UtcNow;x.UsuarioModificacionId=u;await uow.SaveChangesAsync(ct);return Result.Success();}
    public async Task<Result<PaginaResponse<ChoferInternoResponse>>> ListarChoferesAsync(ConsultarCatalogoRequest request,CancellationToken ct=default){var q=db.ChoferesInternos.AsNoTracking();if(request.SoloActivos)q=q.Where(x=>x.Activo);if(!string.IsNullOrWhiteSpace(request.Search)){var t=request.Search.Trim();q=q.Where(x=>x.NombreCompleto.Contains(t)||x.NumeroEmpleado.Contains(t));}var p=await q.OrderBy(x=>x.NombreCompleto).ThenBy(x=>x.ChoferInternoId).PaginarAsync(request,x=>new ChoferInternoResponse(x.ChoferInternoId,x.NombreCompleto,x.NumeroEmpleado,x.Activo,x.UsuarioId,db.UsuariosReferencia.Where(u=>u.UsuarioExternoId==x.UsuarioId).Select(u=>u.NombreCompleto).FirstOrDefault()),ct);return Result<PaginaResponse<ChoferInternoResponse>>.Success(p);}
    /// <remarks>
    /// La tabla de choferes es corta: se filtra por búsqueda en SQL, se traen los choferes y los
    /// usuarios relacionados (vinculados o con el mismo código) en dos consultas, y el estado, los
    /// conteos, el filtro por estado y la página se resuelven en memoria. Los conteos salen del
    /// conjunto buscado sin filtro de estado, para que los chips no cambien al elegir uno.
    /// </remarks>
    public async Task<Result<GestionChoferesResponse>> ListarGestionChoferesAsync(ConsultarGestionChoferesRequest request, CancellationToken ct = default)
    {
        var q = db.ChoferesInternos.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var t = request.Search.Trim();
            q = q.Where(x => x.NombreCompleto.Contains(t) || x.NumeroEmpleado.Contains(t));
        }
        var choferes = await q
            .Select(x => new { x.ChoferInternoId, x.NombreCompleto, x.NumeroEmpleado, x.Activo, x.UsuarioId })
            .ToListAsync(ct);

        var ids = choferes.Where(x => x.UsuarioId != null).Select(x => x.UsuarioId!.Value).Distinct().ToList();
        var codigos = choferes.Select(x => x.NumeroEmpleado).Distinct().ToList();
        var usuarios = await db.UsuariosReferencia.AsNoTracking()
            .Where(u => ids.Contains(u.UsuarioExternoId)
                || (u.EsChofer && u.Activo && u.NumeroEmpleado != null && codigos.Contains(u.NumeroEmpleado)))
            .Select(u => new UsuarioDelVinculo(
                u.UsuarioExternoId, u.NombreCompleto, u.NumeroEmpleado, u.Correo, u.Posicion, u.EsChofer && u.Activo,
                db.ChoferesInternos.Where(c => c.UsuarioId == u.UsuarioExternoId).Select(c => (int?)c.ChoferInternoId).FirstOrDefault(),
                db.ChoferesInternos.Where(c => c.UsuarioId == u.UsuarioExternoId).Select(c => c.NombreCompleto).FirstOrDefault()))
            .ToListAsync(ct);
        var porId = usuarios.ToDictionary(u => u.UsuarioExternoId);
        var porCodigo = usuarios.Where(u => u.ChoferActivo && u.NumeroEmpleado != null)
            .GroupBy(u => u.NumeroEmpleado!).ToDictionary(g => g.Key, g => g.OrderBy(u => u.UsuarioExternoId).First());

        var todos = choferes.Select(c =>
        {
            var vinculado = c.UsuarioId is Guid id ? porId.GetValueOrDefault(id) : null;
            var (estado, motivo) = EstadoVinculo(c.ChoferInternoId, c.NumeroEmpleado, c.Activo, c.UsuarioId, vinculado, porCodigo.GetValueOrDefault(c.NumeroEmpleado));
            return new ChoferGestionResponse(c.ChoferInternoId, c.NombreCompleto, c.NumeroEmpleado, c.Activo, estado, motivo,
                vinculado?.NombreCompleto, vinculado?.Correo, vinculado?.Posicion);
        }).ToList();

        var conteos = new ConteoEstadosChoferResponse(todos.Count,
            todos.Count(x => x.Estado == EstadoVinculoChofer.Vinculado),
            todos.Count(x => x.Estado == EstadoVinculoChofer.Esperando),
            todos.Count(x => x.Estado == EstadoVinculoChofer.Conflicto),
            todos.Count(x => x.Estado == EstadoVinculoChofer.Inactivo));

        var filtrados = todos
            .Where(x => request.Estado is null || x.Estado == request.Estado)
            .OrderBy(x => OrdenEstado(x.Estado)).ThenBy(x => x.NombreCompleto).ThenBy(x => x.ChoferInternoId)
            .ToList();
        var items = filtrados.Skip(request.Salto).Take(request.TamanoNormalizado).ToList();
        return Result<GestionChoferesResponse>.Success(
            new(PaginaResponse<ChoferGestionResponse>.Crear(items, request, filtrados.Count), conteos));
    }

    private sealed record UsuarioDelVinculo(
        Guid UsuarioExternoId, string NombreCompleto, string? NumeroEmpleado, string? Correo, string? Posicion,
        bool ChoferActivo, int? ChoferVinculadoId, string? ChoferVinculadoNombre);

    /// <summary>Spec §5.4, en este orden: inactivo, conflicto (c), (a), (b), vinculado, esperando.</summary>
    private static (EstadoVinculoChofer Estado, string? Motivo) EstadoVinculo(
        int choferId, string codigo, bool activo, Guid? usuarioId, UsuarioDelVinculo? vinculado, UsuarioDelVinculo? porCodigo)
    {
        if (!activo) return (EstadoVinculoChofer.Inactivo, null);
        if (vinculado?.NumeroEmpleado is string suyo && suyo != codigo)
            return (EstadoVinculoChofer.Conflicto, $"El código de su usuario ({suyo}) no coincide con el del chofer. Corrige el código y guarda.");
        if (usuarioId is not null && porCodigo is not null && porCodigo.UsuarioExternoId != usuarioId)
            return (EstadoVinculoChofer.Conflicto, $"Entró {porCodigo.NombreCompleto} con este código, pero el chofer está vinculado a otro usuario. Guarda con Editar para corregirlo.");
        if (usuarioId is null && porCodigo?.ChoferVinculadoId is int otro && otro != choferId)
            return (EstadoVinculoChofer.Conflicto, $"{porCodigo.NombreCompleto} ya está vinculado al chofer {porCodigo.ChoferVinculadoNombre}. Revisa el código.");
        return usuarioId is not null ? (EstadoVinculoChofer.Vinculado, null) : (EstadoVinculoChofer.Esperando, null);
    }

    /// <summary>Lo que hay que atender primero: conflictos, luego los que esperan, vinculados e inactivos.</summary>
    private static int OrdenEstado(EstadoVinculoChofer e) => e switch
    {
        EstadoVinculoChofer.Conflicto => 0,
        EstadoVinculoChofer.Esperando => 1,
        EstadoVinculoChofer.Vinculado => 2,
        _ => 3
    };

    public async Task<Result<ResultadoVinculoChoferResponse>> CrearChoferAsync(GuardarChoferInternoRequest r, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result<ResultadoVinculoChoferResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var v = ValidarChofer(r);
        if (v is not null) return Result<ResultadoVinculoChoferResponse>.Failure(v, ErrorType.Validation);
        var n = CodigoEmpleado.Normalizar(r.NumeroEmpleado)!;
        if (await db.ChoferesInternos.AnyAsync(x => x.NumeroEmpleado == n, ct))
            return Result<ResultadoVinculoChoferResponse>.Failure("El código de empleado ya existe.", ErrorType.Conflict);

        var chofer = new ChoferInterno { NombreCompleto = r.NombreCompleto.Trim(), NumeroEmpleado = n, Activo = true, FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = u };
        db.Add(chofer);
        // Si la persona ya entró con ese código, queda vinculada en el mismo guardado.
        var usuario = await vinculo.IntentarVincularAsync(chofer, u, ct);
        await uow.SaveChangesAsync(ct);
        return Result<ResultadoVinculoChoferResponse>.Success(ResultadoVinculo(chofer, usuario));
    }

    /// <remarks>
    /// Guardar re-evalúa el vínculo siempre, cambie o no el código: sin vínculo a mano, es la única
    /// forma de arreglar un vínculo viejo equivocado o una cuenta de AuthManager recreada.
    /// </remarks>
    public async Task<Result<ResultadoVinculoChoferResponse>> ActualizarChoferAsync(GuardarChoferInternoRequest r, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result<ResultadoVinculoChoferResponse>.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.FindAsync([r.ChoferInternoId], ct);
        if (chofer is null) return Result<ResultadoVinculoChoferResponse>.Failure("El chofer no existe.", ErrorType.NotFound);
        var v = ValidarChofer(r);
        if (v is not null) return Result<ResultadoVinculoChoferResponse>.Failure(v, ErrorType.Validation);
        var n = CodigoEmpleado.Normalizar(r.NumeroEmpleado)!;
        if (await db.ChoferesInternos.AnyAsync(y => y.ChoferInternoId != chofer.ChoferInternoId && y.NumeroEmpleado == n, ct))
            return Result<ResultadoVinculoChoferResponse>.Failure("El código de empleado ya existe.", ErrorType.Conflict);

        var (nombreAnterior, codigoAnterior) = (chofer.NombreCompleto, chofer.NumeroEmpleado);
        chofer.NombreCompleto = r.NombreCompleto.Trim();
        chofer.NumeroEmpleado = n;
        var candidato = await vinculo.CandidatoAsync(chofer, ct);
        var mismoUsuario = candidato?.UsuarioExternoId == chofer.UsuarioId;
        // Quien tiene el usuario vinculado es quien entrega por ese chofer: cambiarlo (o quitarlo) con
        // envíos en camino le daría ese poder a otra persona o dejaría los envíos sin quién los entregue.
        if (!mismoUsuario && await TieneEnviosACargoAsync(chofer.ChoferInternoId, ct))
        {
            (chofer.NombreCompleto, chofer.NumeroEmpleado) = (nombreAnterior, codigoAnterior);
            return Result<ResultadoVinculoChoferResponse>.Failure(EnviosACargo(nombreAnterior, "cambiar su código o su usuario"), ErrorType.Conflict);
        }

        chofer.FechaModificacion = DateTime.UtcNow;
        chofer.UsuarioModificacionId = u;
        var usuario = candidato;
        if (!mismoUsuario)
        {
            chofer.UsuarioId = null;
            usuario = await vinculo.IntentarVincularAsync(chofer, u, ct);
        }
        await uow.SaveChangesAsync(ct);
        return Result<ResultadoVinculoChoferResponse>.Success(ResultadoVinculo(chofer, usuario));
    }

    public async Task<Result> CambiarChoferActivoAsync(int id, bool activo, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var x = await db.ChoferesInternos.FindAsync([id], ct);
        if (x is null) return Result.Failure("El chofer no existe.", ErrorType.NotFound);
        if (!activo && x.Activo && await TieneEnviosACargoAsync(id, ct))
            return Result.Failure(EnviosACargo(x.NombreCompleto, "desactivarlo"), ErrorType.Conflict);
        x.Activo = activo;
        x.FechaModificacion = DateTime.UtcNow;
        x.UsuarioModificacionId = u;
        // Un chofer inactivo no se vincula: si la persona entró mientras tanto, se vincula al habilitarlo.
        if (activo) await vinculo.IntentarVincularAsync(x, u, ct);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
    private static string? ValidarTipo(GuardarTipoTransporteRequest r)=>string.IsNullOrWhiteSpace(r.Codigo)||string.IsNullOrWhiteSpace(r.Nombre)||!Enum.IsDefined(r.Estrategia)?"Código, nombre y estrategia válida son requeridos.":null;

    /// <summary>
    /// Entregas pendientes o confirmadas que todavía no terminaron. Incluye la del chofer anterior
    /// en un cambio en ruta pendiente: está inactiva (el índice admite una sola activa) pero sigue
    /// respondiendo, y vuelve a activarse si el nuevo no lo recibe.
    /// </summary>
    private Task<bool> TieneEnviosACargoAsync(int choferInternoId, CancellationToken ct) =>
        db.AsignacionesChofer.AnyAsync(a => a.ChoferInternoId == choferInternoId
            && (a.Activa || (a.Resultado == ResultadoAsignacionChoferEnum.Reemplazada && a.FechaFin == null)), ct);

    private static string EnviosACargo(string chofer, string accion) =>
        $"{chofer} tiene envíos a su cargo. Para {accion}, primero deben entregarse o pasarse a otro chofer.";

    private static ResultadoVinculoChoferResponse ResultadoVinculo(ChoferInterno chofer, UsuarioReferencia? usuario) =>
        chofer.UsuarioId is not null && usuario is not null
            ? new(chofer.ChoferInternoId, true, usuario.NombreCompleto, usuario.Correo)
            : new(chofer.ChoferInternoId, false, null, null);

    private static string? ValidarChofer(GuardarChoferInternoRequest r)=>string.IsNullOrWhiteSpace(r.NombreCompleto)||string.IsNullOrWhiteSpace(r.NumeroEmpleado)?"El nombre y el código de empleado son obligatorios.":null;
}
