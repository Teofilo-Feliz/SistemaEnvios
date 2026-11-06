using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <remarks>
/// Listar y cambiar es solo del perfil Global (módulo de Configuración); leer un valor no, porque lo
/// usa el worker de alertas. El rango lo fija la base con una restricción CHECK; aquí se valida antes
/// para devolver un mensaje que el usuario entienda. El interruptor de GLPI vive en la misma tabla
/// pero no es un tiempo: tiene su propia sección en Configuración.
/// </remarks>
public sealed class ParametrosSistemaService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj) : IParametrosSistemaService
{
    public async Task<int> ObtenerValorAsync(string codigo, CancellationToken ct = default)
    {
        var valor = await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == codigo).Select(x => (int?)x.Valor).FirstOrDefaultAsync(ct);
        return valor ?? throw new InvalidOperationException(
            $"Falta el parámetro {codigo} en ParametrosSistema. Ejecute el script de custodia en la base.");
    }

    public async Task<Result<IReadOnlyList<ParametroSistemaResponse>>> ListarAsync(CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure)
            return Result<IReadOnlyList<ParametroSistemaResponse>>.Failure(permitido.Error!, permitido.ErrorType);
        var lista = await db.ParametrosSistema.AsNoTracking()
            .Where(x => !ParametrosSistemaCodigos.DeGlpi.Contains(x.Codigo))
            .OrderBy(x => x.Codigo)
            .Select(x => new ParametroSistemaResponse(x.Codigo, x.Valor, x.Unidad, x.Minimo, x.Maximo, x.Descripcion,
                x.FechaModificacion,
                db.UsuariosReferencia.Where(u => u.UsuarioExternoId == x.UsuarioModificacionId)
                    .Select(u => u.NombreCompleto).FirstOrDefault()))
            .ToListAsync(ct);
        return Result<IReadOnlyList<ParametroSistemaResponse>>.Success(lista);
    }

    public async Task<Result> ActualizarAsync(string codigo, ActualizarParametroRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (codigo == ParametrosSistemaCodigos.GlpiValidacionActiva)
            return Result.Failure("La validación con GLPI se cambia desde su sección de Configuración.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var parametro = await db.ParametrosSistema.FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (parametro is null) return Result.Failure("El parámetro no existe.", ErrorType.NotFound);
        if (request.Valor < parametro.Minimo || request.Valor > parametro.Maximo)
            return Result.Failure(
                $"El valor debe estar entre {parametro.Minimo} y {parametro.Maximo} {parametro.Unidad}.", ErrorType.Validation);
        if (request.Valor == parametro.Valor) return Result.Success();

        var fecha = reloj.GetUtcNow().UtcDateTime;
        db.ParametrosSistemaHistorial.Add(new ParametroSistemaHistorial
        {
            Codigo = codigo,
            ValorAnterior = parametro.Valor,
            ValorNuevo = request.Valor,
            UsuarioId = usuarioId,
            Fecha = fecha
        });
        parametro.Valor = request.Valor;
        parametro.FechaModificacion = fecha;
        parametro.UsuarioModificacionId = usuarioId;
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("Otro usuario cambió este parámetro mientras lo editaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
    }
}
