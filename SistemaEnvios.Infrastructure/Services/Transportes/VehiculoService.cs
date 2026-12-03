using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

/// <summary>
/// Catálogo de vehículos de la institución. Todos los datos son obligatorios; la placa se guarda
/// normalizada y es única; un vehículo se deshabilita, no se borra.
/// </summary>
public sealed class VehiculoService(SistemaEnviosDbContext db, IUnitOfWork uow, IUserContext users, TimeProvider reloj) : IVehiculoService
{
    private const int LargoPlaca = 15, LargoMarca = 50, LargoModelo = 50, LargoColor = 30;
    private const string NoExiste = "El vehículo no existe.";

    /// <remarks>
    /// Los conteos salen del conjunto buscado sin el filtro de estado, para que los chips no
    /// cambien al elegir uno. Orden: activos primero, luego por placa.
    /// </remarks>
    public async Task<Result<VehiculosResponse>> ListarAsync(ConsultarVehiculosRequest request, CancellationToken ct = default)
    {
        var q = db.Vehiculos.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var t = request.Search.Trim();
            // La placa se guarda sin espacios: "a 123" también la encuentra.
            var placa = PlacaVehiculo.Normalizar(t)!;
            q = q.Where(x => x.Placa.Contains(placa) || x.Marca.Contains(t) || x.Modelo.Contains(t));
        }

        var todos = await q.CountAsync(ct);
        var activos = await q.CountAsync(x => x.Activo, ct);

        if (request.Activo is bool activo) q = q.Where(x => x.Activo == activo);
        var pagina = await q
            .OrderByDescending(x => x.Activo).ThenBy(x => x.Placa).ThenBy(x => x.VehiculoId)
            .PaginarAsync(request, x => new VehiculoResponse(x.VehiculoId, x.Placa, x.Marca, x.Modelo, x.Color, x.Tipo, x.Activo), ct);

        return Result<VehiculosResponse>.Success(new(pagina, new ConteoVehiculosResponse(todos, activos, todos - activos)));
    }

    public async Task<Result<IReadOnlyList<VehiculoResponse>>> ListarActivosAsync(CancellationToken ct = default)
    {
        var items = await db.Vehiculos.AsNoTracking()
            .Where(x => x.Activo)
            .OrderBy(x => x.Placa).ThenBy(x => x.VehiculoId)
            .Select(x => new VehiculoResponse(x.VehiculoId, x.Placa, x.Marca, x.Modelo, x.Color, x.Tipo, x.Activo))
            .ToListAsync(ct);
        return Result<IReadOnlyList<VehiculoResponse>>.Success(items);
    }

    public async Task<Result<int>> CrearAsync(GuardarVehiculoRequest r, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result<int>.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var v = Validar(r);
        if (v is not null) return Result<int>.Failure(v, ErrorType.Validation);
        var placa = PlacaVehiculo.Normalizar(r.Placa)!;
        if (await db.Vehiculos.AnyAsync(x => x.Placa == placa, ct))
            return Result<int>.Failure(PlacaRepetida(placa), ErrorType.Conflict);

        var x = new Vehiculo
        {
            Placa = placa, Marca = r.Marca!.Trim(), Modelo = r.Modelo!.Trim(), Color = r.Color!.Trim(), Tipo = r.Tipo!.Value,
            Activo = true, FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = u
        };
        db.Add(x);
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Otra pantalla guardó la misma placa entre la comprobación y el guardado (UX_Vehiculos_Placa).
            db.Entry(x).State = EntityState.Detached;
            return Result<int>.Failure(PlacaRepetida(placa), ErrorType.Conflict);
        }
        return Result<int>.Success(x.VehiculoId);
    }

    public async Task<Result> ActualizarAsync(GuardarVehiculoRequest r, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var x = await db.Vehiculos.FindAsync([r.VehiculoId], ct);
        if (x is null) return Result.Failure(NoExiste, ErrorType.NotFound);
        var v = Validar(r);
        if (v is not null) return Result.Failure(v, ErrorType.Validation);
        var placa = PlacaVehiculo.Normalizar(r.Placa)!;
        if (await db.Vehiculos.AnyAsync(y => y.VehiculoId != x.VehiculoId && y.Placa == placa, ct))
            return Result.Failure(PlacaRepetida(placa), ErrorType.Conflict);

        x.Placa = placa;
        x.Marca = r.Marca!.Trim();
        x.Modelo = r.Modelo!.Trim();
        x.Color = r.Color!.Trim();
        x.Tipo = r.Tipo!.Value;
        x.FechaModificacion = DateTime.UtcNow;
        x.UsuarioModificacionId = u;
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
        {
            // Misma carrera que al crear: la placa la tomó otro vehículo entre la comprobación y el guardado.
            return Result.Failure(PlacaRepetida(placa), ErrorType.Conflict);
        }
        return Result.Success();
    }

    public async Task<Result> CambiarActivoAsync(int vehiculoId, bool activo, CancellationToken ct = default)
    {
        if (users.UserId is not Guid u) return Result.Failure("Usuario no identificado.", ErrorType.Unauthorized);
        var x = await db.Vehiculos.FindAsync([vehiculoId], ct);
        if (x is null) return Result.Failure(NoExiste, ErrorType.NotFound);
        if (x.Activo == activo) return Result.Success();
        if (!activo)
        {
            // Solo el plan de hoy (RD) no terminado lo detiene; los de mañana se corrigen al copiar o guardar.
            var chofer = await RutaDelDia.Vigentes(db, DiaRd.Hoy(reloj))
                .Where(p => p.VehiculoId == vehiculoId)
                .Select(p => p.ChoferInterno.NombreCompleto)
                .FirstOrDefaultAsync(ct);
            if (chofer is not null)
                return Result.Failure(
                    $"El vehículo {x.Placa} está en el plan de hoy con {chofer}. Quítelo del plan o marque que terminó su ruta antes de deshabilitarlo.",
                    ErrorType.Conflict);
        }
        x.Activo = activo;
        x.FechaModificacion = DateTime.UtcNow;
        x.UsuarioModificacionId = u;
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static string PlacaRepetida(string placa) => $"Ya existe un vehículo con la placa {placa}.";

    /// <summary>En este orden: faltan datos, tipo, largos (la placa ya normalizada; lo demás recortado).</summary>
    private static string? Validar(GuardarVehiculoRequest r)
    {
        var placa = PlacaVehiculo.Normalizar(r.Placa);
        if (placa is null || string.IsNullOrWhiteSpace(r.Marca) || string.IsNullOrWhiteSpace(r.Modelo)
            || string.IsNullOrWhiteSpace(r.Color) || r.Tipo is null)
            return "Placa, marca, modelo, color y tipo de vehículo son obligatorios.";
        if (!Enum.IsDefined(r.Tipo.Value)) return "El tipo de vehículo no es válido.";
        if (placa.Length > LargoPlaca) return $"La placa admite hasta {LargoPlaca} caracteres.";
        if (r.Marca.Trim().Length > LargoMarca) return $"La marca admite hasta {LargoMarca} caracteres.";
        if (r.Modelo.Trim().Length > LargoModelo) return $"El modelo admite hasta {LargoModelo} caracteres.";
        if (r.Color.Trim().Length > LargoColor) return $"El color admite hasta {LargoColor} caracteres.";
        return null;
    }
}
