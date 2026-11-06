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
public sealed class CatalogoTransporteService(SistemaEnviosDbContext db, IUnitOfWork uow, IUserContext users, IAlcanceEnvios alcance) : ICatalogoTransporteService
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
    public async Task<Result<int>> CrearChoferAsync(GuardarChoferInternoRequest r,CancellationToken ct=default){if(users.UserId is not Guid u)return Result<int>.Failure("Usuario no identificado.",ErrorType.Unauthorized);var v=ValidarChofer(r);if(v is not null)return Result<int>.Failure(v,ErrorType.Validation);var n=r.NumeroEmpleado.Trim().ToUpperInvariant();if(await db.ChoferesInternos.AnyAsync(x=>x.NumeroEmpleado==n,ct))return Result<int>.Failure("El código de empleado ya existe.",ErrorType.Conflict);var x=new ChoferInterno{NombreCompleto=r.NombreCompleto.Trim(),NumeroEmpleado=n,Activo=true,FechaCreacion=DateTime.UtcNow,UsuarioCreacionId=u};db.Add(x);await uow.SaveChangesAsync(ct);return Result<int>.Success(x.ChoferInternoId);}
    public async Task<Result> ActualizarChoferAsync(GuardarChoferInternoRequest r,CancellationToken ct=default){if(users.UserId is not Guid u)return Result.Failure("Usuario no identificado.",ErrorType.Unauthorized);var x=await db.ChoferesInternos.FindAsync([r.ChoferInternoId],ct);if(x is null)return Result.Failure("El chofer no existe.",ErrorType.NotFound);var v=ValidarChofer(r);if(v is not null)return Result.Failure(v,ErrorType.Validation);var n=r.NumeroEmpleado.Trim().ToUpperInvariant();if(await db.ChoferesInternos.AnyAsync(y=>y.ChoferInternoId!=x.ChoferInternoId&&y.NumeroEmpleado==n,ct))return Result.Failure("El código de empleado ya existe.",ErrorType.Conflict);x.NombreCompleto=r.NombreCompleto.Trim();x.NumeroEmpleado=n;x.FechaModificacion=DateTime.UtcNow;x.UsuarioModificacionId=u;await uow.SaveChangesAsync(ct);return Result.Success();}
    public async Task<Result> CambiarChoferActivoAsync(int id,bool activo,CancellationToken ct=default){if(users.UserId is not Guid u)return Result.Failure("Usuario no identificado.",ErrorType.Unauthorized);var x=await db.ChoferesInternos.FindAsync([id],ct);if(x is null)return Result.Failure("El chofer no existe.",ErrorType.NotFound);if(!activo&&x.Activo&&await TieneEnviosACargoAsync(id,ct))return Result.Failure(EnviosACargo(x.NombreCompleto,"desactivarlo"),ErrorType.Conflict);x.Activo=activo;x.FechaModificacion=DateTime.UtcNow;x.UsuarioModificacionId=u;await uow.SaveChangesAsync(ct);return Result.Success();}
    private static string? ValidarTipo(GuardarTipoTransporteRequest r)=>string.IsNullOrWhiteSpace(r.Codigo)||string.IsNullOrWhiteSpace(r.Nombre)||!Enum.IsDefined(r.Estrategia)?"Código, nombre y estrategia válida son requeridos.":null;
    public async Task<Result<IReadOnlyList<UsuarioChoferDisponibleResponse>>> ListarUsuariosChoferDisponiblesAsync(CancellationToken ct = default)
    {
        var usuarios = await db.UsuariosReferencia.AsNoTracking()
            .Where(u => u.EsChofer && u.Activo && !db.ChoferesInternos.Any(c => c.UsuarioId == u.UsuarioExternoId))
            .OrderBy(u => u.NombreCompleto)
            .Select(u => new UsuarioChoferDisponibleResponse(u.UsuarioExternoId, u.NombreCompleto, u.Correo, u.FechaUltimaSincronizacion))
            .ToListAsync(ct);
        return Result<IReadOnlyList<UsuarioChoferDisponibleResponse>>.Success(usuarios);
    }

    /// <remarks>
    /// Solo se vincula a alguien que ya entró con el rol de chofer: así se elige de una lista y nadie
    /// copia identificadores a mano, que es como se vincula a la persona equivocada.
    /// </remarks>
    public async Task<Result> VincularUsuarioAsync(int choferInternoId, Guid? usuarioId, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.FindAsync([choferInternoId], ct);
        if (chofer is null) return Result.Failure("El chofer no existe.", ErrorType.NotFound);
        // Quien tiene el usuario vinculado es quien entrega por ese chofer: cambiarlo con envíos en
        // camino le daría ese poder a otra persona, y quitarlo dejaría los envíos sin quién los entregue.
        if (chofer.UsuarioId != usuarioId && await TieneEnviosACargoAsync(choferInternoId, ct))
            return Result.Failure(EnviosACargo(chofer.NombreCompleto, "cambiar su usuario"), ErrorType.Conflict);

        if (usuarioId is Guid nuevo)
        {
            var esChofer = await db.UsuariosReferencia.AnyAsync(x => x.UsuarioExternoId == nuevo && x.EsChofer && x.Activo, ct);
            if (!esChofer)
                return Result.Failure("Ese usuario no ha entrado al sistema con el rol de chofer.", ErrorType.Validation);
            var otro = await db.ChoferesInternos.AsNoTracking()
                .Where(x => x.UsuarioId == nuevo && x.ChoferInternoId != choferInternoId)
                .Select(x => x.NombreCompleto)
                .FirstOrDefaultAsync(ct);
            if (otro is not null)
                return Result.Failure($"Ese usuario ya está vinculado al chofer {otro}.", ErrorType.Conflict);
        }

        chofer.UsuarioId = usuarioId;
        chofer.FechaModificacion = DateTime.UtcNow;
        chofer.UsuarioModificacionId = u;
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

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

    private static string? ValidarChofer(GuardarChoferInternoRequest r)=>string.IsNullOrWhiteSpace(r.NombreCompleto)||string.IsNullOrWhiteSpace(r.NumeroEmpleado)?"El nombre y el código de empleado son obligatorios.":null;
}
