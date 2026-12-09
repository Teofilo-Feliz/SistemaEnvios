using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Configurations;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="IParentescoService"/>
public sealed class ParentescoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj) : IParentescoService
{
    private const string Repetido = "Ya existe un parentesco con ese nombre.";

    public async Task<Result<IReadOnlyList<ParentescoResponse>>> ListarActivosAsync(CancellationToken ct = default) =>
        Result<IReadOnlyList<ParentescoResponse>>.Success(await ListaAsync(soloActivos: true, ct));

    public async Task<Result<IReadOnlyList<ParentescoResponse>>> ListarAsync(CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return Result<IReadOnlyList<ParentescoResponse>>.Failure(permitido.Error!, permitido.ErrorType);
        return Result<IReadOnlyList<ParentescoResponse>>.Success(await ListaAsync(soloActivos: false, ct));
    }

    public async Task<Result<int>> CrearAsync(GuardarParentescoRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return Result<int>.Failure(permitido.Error!, permitido.ErrorType);
        if (usuario.UserId is not Guid usuarioId)
            return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var nombre = Normalizar(request.Nombre);
        var errorNombre = ValidarNombre(nombre);
        if (errorNombre is not null) return Result<int>.Failure(errorNombre, ErrorType.Validation);
        if (await db.Parentescos.AnyAsync(x => x.Nombre == nombre, ct))
            return Result<int>.Failure(Repetido, ErrorType.Validation);

        // El nuevo va al final de la lista: los de siempre siguen arriba, en el orden de antes.
        var orden = (await db.Parentescos.MaxAsync(x => (int?)x.Orden, ct) ?? 0) + 1;
        var fecha = reloj.GetUtcNow().UtcDateTime;
        var parentesco = new Parentesco
        {
            Nombre = nombre!,
            Orden = orden,
            Activo = true,
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
        db.Parentescos.Add(parentesco);
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Parentescos, $"Parentesco «{nombre}»", null, "Creado", usuarioId, fecha);
        var guardado = await GuardarAsync(ct);
        return guardado.IsFailure
            ? Result<int>.Failure(guardado.Error!, guardado.ErrorType)
            : Result<int>.Success(parentesco.ParentescoId);
    }

    /// <remarks>
    /// Los envíos guardan el texto: los que ya tienen el nombre anterior lo conservan, y al
    /// editarlos se sigue aceptando (ver TransporteService.ValidarDetalleAsync).
    /// </remarks>
    public async Task<Result> RenombrarAsync(int parentescoId, GuardarParentescoRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var parentesco = await db.Parentescos.FirstOrDefaultAsync(x => x.ParentescoId == parentescoId, ct);
        if (parentesco is null) return Result.Failure("El parentesco no existe.", ErrorType.NotFound);
        var nombre = Normalizar(request.Nombre);
        var errorNombre = ValidarNombre(nombre);
        if (errorNombre is not null) return Result.Failure(errorNombre, ErrorType.Validation);
        if (parentesco.Nombre == nombre) return Result.Success();
        if (await db.Parentescos.AnyAsync(x => x.ParentescoId != parentescoId && x.Nombre == nombre, ct))
            return Result.Failure(Repetido, ErrorType.Validation);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Parentescos, "Nombre de un parentesco", parentesco.Nombre, nombre, usuarioId, fecha);
        parentesco.Nombre = nombre!;
        parentesco.FechaModificacion = fecha;
        parentesco.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    /// <remarks>
    /// No se borra: desactivado deja de ofrecerse y de aceptarse en los transportes nuevos, pero
    /// el que ya lo tenía lo conserva y se puede seguir editando.
    /// </remarks>
    public async Task<Result> CambiarActivoAsync(int parentescoId, bool activo, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var parentesco = await db.Parentescos.FirstOrDefaultAsync(x => x.ParentescoId == parentescoId, ct);
        if (parentesco is null) return Result.Failure("El parentesco no existe.", ErrorType.NotFound);
        if (parentesco.Activo == activo) return Result.Success();

        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Parentescos, $"Parentesco «{parentesco.Nombre}»",
            RegistroConfiguracion.Activo(parentesco.Activo), RegistroConfiguracion.Activo(activo), usuarioId, fecha);
        parentesco.Activo = activo;
        parentesco.FechaModificacion = fecha;
        parentesco.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    private async Task<IReadOnlyList<ParentescoResponse>> ListaAsync(bool soloActivos, CancellationToken ct)
    {
        var query = db.Parentescos.AsNoTracking();
        if (soloActivos) query = query.Where(x => x.Activo);
        return await query.OrderBy(x => x.Orden).ThenBy(x => x.ParentescoId)
            .Select(x => new ParentescoResponse(x.ParentescoId, x.Nombre, x.Orden, x.Activo))
            .ToListAsync(ct);
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : Regex.Replace(texto.Trim(), @"\s+", " ");

    private static string? ValidarNombre(string? nombre) =>
        nombre is null ? "Escriba el nombre del parentesco."
        : nombre.Length > ParentescoConfiguration.LargoNombre
            ? $"El nombre no puede exceder los {ParentescoConfiguration.LargoNombre} caracteres."
            : null;

    private async Task<Result> GuardarAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                "Otro administrador cambió este parentesco mientras lo editaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        catch (DbUpdateException ex) when (IndiceUnico.Choca(ex, "UX_Parentescos_Nombre"))
        {
            // Dos administradores crearon o renombraron al mismo nombre a la vez: lo para el índice
            // único. Otro fallo de la base sube tal cual, como en los demás servicios.
            return Result.Failure(Repetido, ErrorType.Validation);
        }
    }
}
