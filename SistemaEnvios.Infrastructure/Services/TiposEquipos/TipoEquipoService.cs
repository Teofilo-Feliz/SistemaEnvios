using FluentValidation;
using SistemaEnvios.Application.DTOs.Common;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.TiposEquipos;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.TiposEquipos;

public sealed class TipoEquipoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IValidator<GuardarTipoEquipoRequest> validator,
    IUserContext userContext,
    IAlcanceEnvios alcance) : ITipoEquipoService
{
    public async Task<Result<TipoEquipoResponse>> ObtenerAsync(int tipoEquipoId, CancellationToken cancellationToken = default)
    {
        var tipo = await db.TiposEquipo.AsNoTracking().Where(x => x.TipoEquipoId == tipoEquipoId)
            .Select(x => new TipoEquipoResponse(x.TipoEquipoId, x.Nombre, x.Activo)).FirstOrDefaultAsync(cancellationToken);
        return tipo is null ? Result<TipoEquipoResponse>.Failure("El tipo de equipo no existe.", ErrorType.NotFound) : Result<TipoEquipoResponse>.Success(tipo);
    }

    public async Task<Result<PaginaResponse<TipoEquipoResponse>>> ListarAsync(ConsultarCatalogoRequest request, CancellationToken cancellationToken = default)
    {
        var query = db.TiposEquipo.AsNoTracking();
        if (request.SoloActivos) query = query.Where(x => x.Activo);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = request.Search.Trim();
            query = query.Where(x => x.Nombre.Contains(termino));
        }
        var pagina = await query.OrderBy(x => x.Nombre).ThenBy(x => x.TipoEquipoId)
            .PaginarAsync(request, x => new TipoEquipoResponse(x.TipoEquipoId, x.Nombre, x.Activo), cancellationToken);
        return Result<PaginaResponse<TipoEquipoResponse>>.Success(pagina);
    }

    public async Task<Result<int>> CrearAsync(GuardarTipoEquipoRequest request, CancellationToken cancellationToken = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, cancellationToken);
        if (permitido.IsFailure) return Result<int>.Failure(permitido.Error!, permitido.ErrorType);
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return Result<int>.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId) return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (request.TipoEquipoId != 0) return Result<int>.Failure("El identificador no debe enviarse al crear un tipo de equipo.", ErrorType.Validation);
        var nombre = request.Nombre.Trim();
        if (await db.TiposEquipo.AnyAsync(x => x.Nombre == nombre, cancellationToken)) return Result<int>.Failure("Ya existe un tipo de equipo con el nombre indicado.", ErrorType.Conflict);

        var fecha = DateTime.UtcNow;
        var tipo = new TipoEquipo { Nombre = nombre, Activo = true, FechaCreacion = fecha, UsuarioCreacionId = usuarioId };
        db.TiposEquipo.Add(tipo);
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposEquipo, $"Tipo de equipo «{nombre}»", null, "Creado", usuarioId, fecha);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<int>.Success(tipo.TipoEquipoId);
    }

    public async Task<Result> ActualizarAsync(GuardarTipoEquipoRequest request, CancellationToken cancellationToken = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, cancellationToken);
        if (permitido.IsFailure) return permitido;
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return Result.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (request.TipoEquipoId <= 0) return Result.Failure("El identificador del tipo de equipo es requerido.", ErrorType.Validation);
        var tipo = await db.TiposEquipo.FindAsync([request.TipoEquipoId], cancellationToken);
        if (tipo is null) return Result.Failure("El tipo de equipo no existe.", ErrorType.NotFound);
        var nombre = request.Nombre.Trim();
        if (await db.TiposEquipo.AnyAsync(x => x.TipoEquipoId != request.TipoEquipoId && x.Nombre == nombre, cancellationToken)) return Result.Failure("Ya existe un tipo de equipo con el nombre indicado.", ErrorType.Conflict);
        if (tipo.Nombre == nombre) return Result.Success();
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposEquipo, "Nombre de un tipo de equipo", tipo.Nombre, nombre, usuarioId, DateTime.UtcNow);
        tipo.Nombre = nombre;
        tipo.FechaModificacion = DateTime.UtcNow;
        tipo.UsuarioModificacionId = usuarioId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <remarks>
    /// No se borra un tipo: hay equipos que lo referencian. Inactivo deja de ofrecerse al registrar
    /// equipos nuevos; los existentes lo conservan.
    /// </remarks>
    public async Task<Result> CambiarActivoAsync(int tipoEquipoId, bool activo, CancellationToken cancellationToken = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, cancellationToken);
        if (permitido.IsFailure) return permitido;
        if (userContext.UserId is not Guid usuarioId) return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var tipo = await db.TiposEquipo.FindAsync([tipoEquipoId], cancellationToken);
        if (tipo is null) return Result.Failure("El tipo de equipo no existe.", ErrorType.NotFound);
        if (tipo.Activo == activo) return Result.Success();
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposEquipo, $"Tipo de equipo «{tipo.Nombre}»",
            RegistroConfiguracion.Activo(tipo.Activo), RegistroConfiguracion.Activo(activo), usuarioId, DateTime.UtcNow);
        tipo.Activo = activo;
        tipo.FechaModificacion = DateTime.UtcNow;
        tipo.UsuarioModificacionId = usuarioId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
