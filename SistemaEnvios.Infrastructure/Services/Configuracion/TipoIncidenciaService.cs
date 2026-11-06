using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="ITipoIncidenciaService"/>
public sealed partial class TipoIncidenciaService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj) : ITipoIncidenciaService
{
    private const int LargoNombre = 100;
    private const int LargoCodigo = 30;

    public async Task<Result<IReadOnlyList<TipoIncidenciaResponse>>> ListarAsync(
        ConsultarTiposIncidenciaRequest request, CancellationToken ct = default)
    {
        var query = db.TiposIncidencia.AsNoTracking();
        if (request.SoloActivos) query = query.Where(x => x.Activo);
        if (!string.IsNullOrWhiteSpace(request.Ambito))
        {
            var ambito = request.Ambito.Trim().ToUpperInvariant();
            query = query.Where(x => x.Ambito == ambito);
        }
        var lista = await query.OrderBy(x => x.Ambito).ThenBy(x => x.Nombre)
            .Select(x => new TipoIncidenciaResponse(x.Codigo, x.Nombre, x.Ambito, x.Activo, x.Sistema))
            .ToListAsync(ct);
        return Result<IReadOnlyList<TipoIncidenciaResponse>>.Success(lista);
    }

    public async Task<Result<string>> CrearAsync(CrearTipoIncidenciaRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return Result<string>.Failure(permitido.Error!, permitido.ErrorType);
        if (usuario.UserId is not Guid usuarioId)
            return Result<string>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var nombre = Normalizar(request.Nombre);
        var errorNombre = ValidarNombre(nombre);
        if (errorNombre is not null) return Result<string>.Failure(errorNombre, ErrorType.Validation);
        var ambito = request.Ambito?.Trim().ToUpperInvariant() ?? "";
        if (!AmbitosIncidencia.Todos.Contains(ambito))
            return Result<string>.Failure("Seleccione dónde se usa el tipo: del tramo o por equipo.", ErrorType.Validation);

        // El código es interno: si no lo escriben, sale del nombre ("Robo del vehículo" → ROBO_DEL_VEHICULO).
        var codigo = string.IsNullOrWhiteSpace(request.Codigo) ? CodigoDesde(nombre!) : request.Codigo.Trim().ToUpperInvariant();
        if (!CodigoValido().IsMatch(codigo))
            return Result<string>.Failure(
                $"El código debe tener de 2 a {LargoCodigo} caracteres: letras sin acentos, números o guion bajo.",
                ErrorType.Validation);
        if (await db.TiposIncidencia.AnyAsync(x => x.Codigo == codigo, ct))
            return Result<string>.Failure($"Ya existe un tipo de incidencia con el código {codigo}.", ErrorType.Conflict);
        if (await db.TiposIncidencia.AnyAsync(x => x.Nombre == nombre, ct))
            return Result<string>.Failure("Ya existe un tipo de incidencia con ese nombre.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        db.TiposIncidencia.Add(new TipoIncidencia
        {
            Codigo = codigo,
            Nombre = nombre!,
            Ambito = ambito,
            Activo = true,
            Sistema = false,
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        });
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposIncidencia,
            $"Tipo de incidencia «{nombre}» ({codigo})", null,
            $"Creado · {AmbitosIncidencia.Nombre(ambito)}", usuarioId, fecha);
        var guardado = await GuardarAsync(ct);
        return guardado.IsFailure ? Result<string>.Failure(guardado.Error!, guardado.ErrorType) : Result<string>.Success(codigo);
    }

    public async Task<Result> RenombrarAsync(string codigo, ActualizarTipoIncidenciaRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var tipo = await db.TiposIncidencia.FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (tipo is null) return Result.Failure("El tipo de incidencia no existe.", ErrorType.NotFound);
        var nombre = Normalizar(request.Nombre);
        var errorNombre = ValidarNombre(nombre);
        if (errorNombre is not null) return Result.Failure(errorNombre, ErrorType.Validation);
        if (tipo.Nombre == nombre) return Result.Success();
        if (await db.TiposIncidencia.AnyAsync(x => x.Codigo != codigo && x.Nombre == nombre, ct))
            return Result.Failure("Ya existe un tipo de incidencia con ese nombre.", ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposIncidencia,
            $"Nombre del tipo de incidencia {tipo.Codigo}", tipo.Nombre, nombre, usuarioId, fecha);
        tipo.Nombre = nombre!;
        tipo.FechaModificacion = fecha;
        tipo.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    /// <remarks>
    /// Desactivar no toca las incidencias ya registradas: conservan su tipo. Solo deja de
    /// ofrecerse y de aceptarse en las nuevas.
    /// </remarks>
    public async Task<Result> CambiarActivoAsync(string codigo, bool activo, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var tipo = await db.TiposIncidencia.FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (tipo is null) return Result.Failure("El tipo de incidencia no existe.", ErrorType.NotFound);
        if (tipo.Activo == activo) return Result.Success();
        if (!activo && await db.TiposIncidencia.CountAsync(x => x.Ambito == tipo.Ambito && x.Activo, ct) == 1)
            return Result.Failure(
                $"Es el único tipo activo {AmbitosIncidencia.Nombre(tipo.Ambito).ToLowerInvariant()}: " +
                "sin él no se podrían registrar esas incidencias. Active otro antes.",
                ErrorType.Conflict);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiposIncidencia,
            $"Tipo de incidencia «{tipo.Nombre}» ({tipo.Codigo})",
            RegistroConfiguracion.Activo(tipo.Activo), RegistroConfiguracion.Activo(activo), usuarioId, fecha);
        tipo.Activo = activo;
        tipo.FechaModificacion = fecha;
        tipo.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : Regex.Replace(texto.Trim(), @"\s+", " ");

    private static string? ValidarNombre(string? nombre) =>
        nombre is null ? "Escriba el nombre del tipo de incidencia."
        : nombre.Length > LargoNombre ? $"El nombre no puede exceder los {LargoNombre} caracteres."
        : null;

    private static string CodigoDesde(string nombre)
    {
        var sinAcentos = new StringBuilder();
        foreach (var c in nombre.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sinAcentos.Append(c);
        var codigo = Regex.Replace(sinAcentos.ToString().ToUpperInvariant(), "[^A-Z0-9]+", "_").Trim('_');
        return codigo.Length <= LargoCodigo ? codigo : codigo[..LargoCodigo].TrimEnd('_');
    }

    [GeneratedRegex("^[A-Z0-9_]{2,30}$")]
    private static partial Regex CodigoValido();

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
                "Otro administrador cambió este tipo mientras lo editaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        catch (DbUpdateException)
        {
            return Result.Failure("Ya existe un tipo de incidencia con ese código o nombre.", ErrorType.Conflict);
        }
    }
}
