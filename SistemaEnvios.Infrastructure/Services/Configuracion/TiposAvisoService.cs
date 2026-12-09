using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="ITiposAvisoService"/>
/// <remarks>
/// Lo aplica <see cref="RepartoAvisosInterceptor"/> al guardar cada aviso; guardar aquí quita su
/// caché para que el cambio valga desde el siguiente aviso. GLOBAL (los avisos de GLPI que hoy solo
/// ve el Global) no es columna: no se lista ni se toca.
/// </remarks>
public sealed class TiposAvisoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj,
    IMemoryCache cache) : ITiposAvisoService
{
    /// <summary>Las columnas de área, en el orden de la pantalla, con su nombre para el historial.</summary>
    private static readonly (string Rol, string Nombre)[] Areas =
    [
        (AvisosDeCustodia.DestinoTecnologia, "Tecnología"),
        (AvisosDeCustodia.DestinoTransportacion, "Transportación"),
        (AvisosDeCustodia.DestinoTramite, "Trámite y Archivo"),
        (AvisosDeCustodia.DestinoFilial, "Filial")
    ];

    public async Task<Result<IReadOnlyList<TipoAvisoResponse>>> ListarAsync(CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return Result<IReadOnlyList<TipoAvisoResponse>>.Failure(permitido.Error!, permitido.ErrorType);

        var tipos = await db.TiposAviso.AsNoTracking().Include(x => x.Destinos)
            .OrderBy(x => x.Nombre).ToListAsync(ct);
        return Result<IReadOnlyList<TipoAvisoResponse>>.Success(
            [.. tipos.Select(x => new TipoAvisoResponse(x.Codigo, x.Nombre, x.Descripcion, x.Activo, x.Suena, x.Bloqueado, x.AdmiteFilial,
                [.. Areas.Select(a =>
                {
                    var destino = x.Destinos.FirstOrDefault(d => d.Rol == a.Rol);
                    return new AreaAvisoResponse(a.Rol, destino?.Activo ?? false, destino?.DeOrigen ?? false);
                })]))]);
    }

    public async Task<Result> GuardarAsync(string codigo, GuardarTipoAvisoRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var tipo = await db.TiposAviso.Include(x => x.Destinos).FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (tipo is null) return Result.Failure("El aviso no existe.", ErrorType.NotFound);
        if (request.Areas is null) return Result.Failure("Indique las áreas que reciben el aviso.", ErrorType.Validation);

        var pedidas = request.Areas.Select(x => (x ?? "").Trim().ToUpperInvariant()).Distinct().ToHashSet();
        if (pedidas.Any(x => Areas.All(a => a.Rol != x)))
            return Result.Failure("Las áreas válidas son Tecnología, Transportación, Trámite y Archivo y Filial.", ErrorType.Validation);
        if (tipo.Bloqueado && !request.Activo)
            return Result.Failure($"«{tipo.Nombre}» no se puede apagar: lleva a quien debe actuar.", ErrorType.Validation);
        var origenQuitada = tipo.Destinos.FirstOrDefault(d => d.DeOrigen && Areas.Any(a => a.Rol == d.Rol) && !pedidas.Contains(d.Rol));
        if (tipo.Bloqueado && origenQuitada is not null)
            return Result.Failure($"A «{tipo.Nombre}» no se le puede quitar {NombreDe(origenQuitada.Rol)}: es el área que actúa. Sí se le pueden agregar otras.",
                ErrorType.Validation);
        if (!tipo.AdmiteFilial && pedidas.Contains(AvisosDeCustodia.DestinoFilial))
            return Result.Failure($"«{tipo.Nombre}» no es de un envío: no hay filial a quien avisar.", ErrorType.Validation);

        var fecha = reloj.GetUtcNow().UtcDateTime;
        var elemento = $"Aviso «{tipo.Nombre}»";
        if (tipo.Activo != request.Activo)
        {
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Avisos, elemento,
                RegistroConfiguracion.Activo(tipo.Activo), RegistroConfiguracion.Activo(request.Activo), usuarioId, fecha);
            tipo.Activo = request.Activo;
        }
        if (tipo.Suena != request.Suena)
        {
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Avisos, $"{elemento}: sonido",
                Sonido(tipo.Suena), Sonido(request.Suena), usuarioId, fecha);
            tipo.Suena = request.Suena;
        }

        var antes = TextoAreas(tipo.Destinos.Where(d => d.Activo).Select(d => d.Rol));
        foreach (var (rol, _) in Areas)
        {
            var destino = tipo.Destinos.FirstOrDefault(d => d.Rol == rol);
            var encendida = pedidas.Contains(rol);
            if (destino is not null) destino.Activo = encendida;
            // Un área nueva no es de origen: el interceptor le manda una copia del aviso.
            else if (encendida) tipo.Destinos.Add(new TipoAvisoDestino { Codigo = tipo.Codigo, Rol = rol, Activo = true, DeOrigen = false });
        }
        var despues = TextoAreas(tipo.Destinos.Where(d => d.Activo).Select(d => d.Rol));
        if (antes != despues)
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.Avisos, $"{elemento}: áreas", antes, despues, usuarioId, fecha);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dos administradores agregaron la misma área a la vez: lo para la clave primaria.
            return Result.Failure("Otro administrador cambió este aviso mientras lo editaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        cache.Remove(RepartoAvisosInterceptor.ClaveCache);
        return Result.Success();
    }

    private static string NombreDe(string rol) => Areas.FirstOrDefault(a => a.Rol == rol).Nombre ?? rol;

    private static string Sonido(bool suena) => suena ? "Suena" : "No suena";

    /// <summary>Las áreas columna encendidas, en el orden de la pantalla. GLOBAL no se nombra.</summary>
    private static string TextoAreas(IEnumerable<string> roles)
    {
        var lista = roles.ToHashSet();
        var nombres = Areas.Where(a => lista.Contains(a.Rol)).Select(a => a.Nombre).ToList();
        return nombres.Count == 0 ? "Ninguna" : string.Join(", ", nombres);
    }
}
