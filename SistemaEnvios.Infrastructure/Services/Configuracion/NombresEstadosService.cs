using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Configurations;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="INombresEstadosService"/>
/// <remarks>
/// Cambiar el nombre no toca el flujo: todo el sistema decide por el código. Los movimientos ya
/// escritos guardan su propio nombre (SelloNombreEstadoInterceptor), así que tampoco cambian.
/// </remarks>
public sealed class NombresEstadosService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj) : INombresEstadosService
{
    private const string Repetido = "Ya hay un estado con ese nombre.";

    public async Task<IReadOnlyList<NombreEstadoResponse>> ListarAsync(CancellationToken ct = default) =>
        // Tabla corta y fija (unas 30 filas): se entrega entera, sin paginar, incluidos los
        // retirados, que siguen apareciendo en envíos viejos.
        await db.EstadosEnvio.AsNoTracking().OrderBy(x => x.EstadoEnvioId)
            .Select(x => new NombreEstadoResponse(x.Codigo, x.Nombre, x.Descripcion, x.Activo, x.EsFinal, x.HorasAtrasado))
            .ToListAsync(ct);

    public async Task<Result> RenombrarAsync(int estadoEnvioId, RenombrarEstadoRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var estado = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.EstadoEnvioId == estadoEnvioId, ct);
        if (estado is null) return Result.Failure("El estado no existe.", ErrorType.NotFound);

        var nombre = Normalizar(request.Nombre);
        if (nombre is null) return Result.Failure("Escriba el nombre del estado.", ErrorType.Validation);
        if (nombre.Length > EstadoEnvioConfiguration.LargoNombre)
            return Result.Failure($"El nombre no puede exceder los {EstadoEnvioConfiguration.LargoNombre} caracteres.", ErrorType.Validation);
        var descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
        if (descripcion?.Length > EstadoEnvioConfiguration.LargoDescripcion)
            return Result.Failure($"La descripción no puede exceder los {EstadoEnvioConfiguration.LargoDescripcion} caracteres.", ErrorType.Validation);

        var cambiaNombre = estado.Nombre != nombre;
        var cambiaDescripcion = estado.Descripcion != descripcion;
        if (!cambiaNombre && !cambiaDescripcion) return Result.Success();
        // Solo si cambia el nombre: si queda igual, no se crea ninguna repetición nueva.
        // ToLower y no la intercalación, para que la regla sea la misma en cualquier base.
        if (cambiaNombre)
        {
            var minusculas = nombre.ToLower();
            if (await db.EstadosEnvio.AnyAsync(x => x.EstadoEnvioId != estadoEnvioId && x.Nombre.ToLower() == minusculas, ct))
                return Result.Failure(Repetido, ErrorType.Validation);
        }

        var fecha = reloj.GetUtcNow().UtcDateTime;
        if (cambiaNombre)
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.NombresEstados, "Nombre de un estado",
                estado.Nombre, nombre, usuarioId, fecha);
        if (cambiaDescripcion)
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.NombresEstados, $"Descripción de «{nombre}»",
                estado.Descripcion, descripcion, usuarioId, fecha);
        estado.Nombre = nombre;
        estado.Descripcion = descripcion;
        estado.FechaModificacion = fecha;
        estado.UsuarioModificacionId = usuarioId;
        await unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : Regex.Replace(texto.Trim(), @"\s+", " ");
}
