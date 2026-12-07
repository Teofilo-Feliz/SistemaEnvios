using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Infrastructure.Services.Dashboard;

/// <summary>
/// Las pestañas y el selector del Dashboard general. Se aplican DESPUÉS del filtro de alcance:
/// solo achican lo que el perfil ya deja ver, nunca lo amplían. Por eso "Vista de grupo" y
/// "Vista global" son la misma consulta (el alcance del perfil); la pantalla muestra una u otra
/// según el perfil, y "Vista personal" deja solo los envíos que solicitó el usuario.
/// </summary>
public static class FiltroTablero
{
    public const string VistaPersonal = "personal";

    public const string ModuloGeneral = "general";
    public const string ModuloTransportes = "transportes";
    public const string ModuloTecnologia = "tecnologia";
    public const string ModuloIncidencias = "incidencias";
    public const string ModuloEquipos = "equipos";

    /// <summary>Un módulo que no se conoce cuenta como el general, igual que si no viniera.</summary>
    public static string Modulo(string? modulo) =>
        modulo?.Trim().ToLowerInvariant() switch
        {
            ModuloTransportes => ModuloTransportes,
            ModuloTecnologia => ModuloTecnologia,
            ModuloIncidencias => ModuloIncidencias,
            ModuloEquipos => ModuloEquipos,
            _ => ModuloGeneral
        };

    public static IQueryable<Envio> Aplicar(IQueryable<Envio> envios, string? vista, string? modulo, Guid? usuarioId)
    {
        if (string.Equals(vista?.Trim(), VistaPersonal, StringComparison.OrdinalIgnoreCase))
        {
            // Sin usuario identificado no hay "míos": mejor nada que todo.
            if (usuarioId is not { } id) return envios.Where(_ => false);
            envios = envios.Where(x => x.UsuarioSolicitanteId == id);
        }

        var etapas = EstadoEnvioCodigos.EtapasTransportacion;
        return Modulo(modulo) switch
        {
            // Pasó o está pasando por Transportación: tiene transporte, tuvo chofer o está en una
            // de sus etapas.
            ModuloTransportes => envios.Where(x =>
                x.Transporte != null || x.AsignacionesChofer.Any() || etapas.Contains(x.EstadoEnvio.Codigo)),
            ModuloTecnologia => envios.Where(x => x.Direccion == DireccionEnvioEnum.HaciaTecnologia),
            ModuloIncidencias => envios.Where(x => x.Incidencias.Any()),
            // Equipos cuenta sobre todos los envíos; lo que cambia son sus indicadores.
            _ => envios
        };
    }
}
