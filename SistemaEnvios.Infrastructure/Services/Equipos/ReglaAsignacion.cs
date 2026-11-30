using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Qué equipo puede ir en un envío según su filial asignada (<see cref="Equipo.UbicacionAsignadaId"/>):
/// <list type="bullet">
/// <item>descartado, en ninguno;</item>
/// <item>desde una filial, solo los asignados a esa filial;</item>
/// <item>de Tecnología a una filial, solo los asignados a esa filial destino (para mandar otro hay
/// que asignarlo antes, con «Asignar a filial»).</item>
/// </list>
/// La usan crear un envío, agregar un equipo y guardar los equipos de un envío, con el mismo texto.
/// </summary>
/// <remarks>
/// Quien llama tiene que haber leído el equipo de la base en ese momento (no de una caché), y con
/// <see cref="Equipo.UbicacionAsignada"/> cargada para nombrar la filial en el mensaje.
/// </remarks>
public static class ReglaAsignacion
{
    public static Result Validar(Equipo equipo, Envio envio)
    {
        var nombre = equipo.CodigoActivo ?? equipo.NumeroSerie ?? $"#{equipo.EquipoId}";

        if (equipo.EstadoInventario == EstadoInventarioEquipoEnum.DadoDeBaja)
            return Result.Failure($"El equipo {nombre} está descartado.", ErrorType.Conflict);

        // Desde una filial (hacia Tecnología): solo los suyos.
        if (envio.Direccion == DireccionEnvioEnum.HaciaTecnologia)
            return equipo.UbicacionAsignadaId == envio.UbicacionOrigenId
                ? Result.Success()
                : Result.Failure($"El equipo {nombre} no está asignado a esta filial.", ErrorType.Conflict);

        // Desde Tecnología hacia una filial: solo los asignados a ese destino.
        if (equipo.UbicacionAsignadaId == envio.UbicacionDestinoId)
            return Result.Success();
        var situacion = equipo.UbicacionAsignadaId is null
            ? "no está asignado a ninguna filial"
            : $"está asignado a {equipo.UbicacionAsignada?.Nombre ?? $"la ubicación #{equipo.UbicacionAsignadaId}"}";
        return Result.Failure(
            $"El equipo {nombre} {situacion}. Use «Asignar a filial» en Equipos.",
            ErrorType.Conflict);
    }
}
