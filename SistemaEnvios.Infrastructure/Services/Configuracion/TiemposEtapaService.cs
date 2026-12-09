using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Envios;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="ITiemposEtapaService"/>
/// <remarks>
/// Solo guarda los dos números: el semáforo se calcula al leer (SemaforoEtapa), así que un cambio
/// vale desde la siguiente consulta, sin recalcular nada guardado.
/// </remarks>
public sealed class TiemposEtapaService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    TimeProvider reloj,
    SemaforoEtapaService semaforos) : ITiemposEtapaService
{
    /// <summary>
    /// Unos 291 días: más que eso ya no es un tiempo objetivo, es un error al escribir. El mismo tope
    /// que el CHECK de la base (CK_EstadosEnvio_TiemposEtapaRango) y que la pantalla.
    /// </summary>
    public const int MaxHoras = 7000;

    public const string AtrasadoNoMayor = "El tiempo de atrasado debe ser mayor que el de atención.";

    public async Task<Result> CambiarAsync(int estadoEnvioId, CambiarTiemposEtapaRequest request, CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var estado = await db.EstadosEnvio.FirstOrDefaultAsync(x => x.EstadoEnvioId == estadoEnvioId, ct);
        if (estado is null) return Result.Failure("El estado no existe.", ErrorType.NotFound);
        if (estado.EsFinal)
            return Result.Failure("Un estado final no lleva tiempo objetivo: el envío ya terminó.", ErrorType.Validation);

        if (FueraDeRango(request.HorasAtencion) || FueraDeRango(request.HorasAtrasado))
            return Result.Failure($"Los tiempos van de 1 a {MaxHoras} horas, o vacíos para no avisar.", ErrorType.Validation);
        if (request.HorasAtencion is { } atencion && request.HorasAtrasado is { } atrasado && atrasado <= atencion)
            return Result.Failure(AtrasadoNoMayor, ErrorType.Validation);

        var cambiaAtencion = estado.HorasAtencion != request.HorasAtencion;
        var cambiaAtrasado = estado.HorasAtrasado != request.HorasAtrasado;
        if (!cambiaAtencion && !cambiaAtrasado) return Result.Success();

        var fecha = reloj.GetUtcNow().UtcDateTime;
        if (cambiaAtencion)
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiemposEtapa, $"Atención de «{estado.Nombre}»",
                Texto(estado.HorasAtencion), Texto(request.HorasAtencion), usuarioId, fecha);
        if (cambiaAtrasado)
            RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.TiemposEtapa, $"Atrasado de «{estado.Nombre}»",
                Texto(estado.HorasAtrasado), Texto(request.HorasAtrasado), usuarioId, fecha);
        estado.HorasAtencion = request.HorasAtencion;
        estado.HorasAtrasado = request.HorasAtrasado;
        estado.FechaModificacion = fecha;
        estado.UsuarioModificacionId = usuarioId;
        await unitOfWork.SaveChangesAsync(ct);
        // La lista, el tablero y las tarjetas recuerdan los tiempos un minuto: que valgan ya.
        semaforos.Invalidar();
        return Result.Success();
    }

    private static bool FueraDeRango(int? horas) => horas is < 1 or > MaxHoras;

    // Vacío queda vacío en el historial, como "sin descripción" en Nombres de los estados.
    private static string? Texto(int? horas) => horas is null ? null : $"{horas} h";
}
