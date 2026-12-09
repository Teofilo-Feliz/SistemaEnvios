using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Los parámetros de 20261202_MasConfigurables.sql con su unidad y rango, para fijarlos en una
/// prueba. Sin sembrarlos, el código usa el valor de siempre (ParametrosSistemaPorOmision).
/// </summary>
internal static class ParametrosDePrueba
{
    /// <summary>Código → (valor inicial, unidad, mínimo, máximo), como en el script.</summary>
    internal static readonly IReadOnlyDictionary<string, (int Valor, string Unidad, int Minimo, int Maximo)> MasConfigurables =
        new Dictionary<string, (int, string, int, int)>
        {
            [ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia] = (72, "horas", 1, 168),
            [ParametrosSistemaCodigos.MaxEnviosPorSalida] = (15, "envíos", 1, 30),
            [ParametrosSistemaCodigos.MaxEquiposPorAsignacion] = (50, "equipos", 1, 200),
            [ParametrosSistemaCodigos.MinCaracteresMotivo] = (3, "caracteres", 3, 100),
            [ParametrosSistemaCodigos.DiasHistorialPorDefecto] = (7, "días", 1, 92),
            [ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi] = (1, "días", 1, 30),
            [ParametrosSistemaCodigos.SonidoNotificacionesActivo] = (1, "sí/no", 0, 1),
            // 20261208_PlanDelDia.sql: el interruptor del plan del día, apagado al empezar.
            [ParametrosSistemaCodigos.PlanDiarioRequerido] = (0, "sí/no", 0, 1),
            // 20261209_CalendarioLaboral.sql: lunes a sábado, tiempo laboral encendido.
            [ParametrosSistemaCodigos.DiasLaborables] = (63, "días", 1, 127),
            [ParametrosSistemaCodigos.AlertasSoloTiempoLaboral] = (1, "sí/no", 0, 1),
            // 20261209_IntervaloPantallas.sql: cada cuánto se actualizan las pantallas abiertas.
            [ParametrosSistemaCodigos.SegActualizacionPantallas] = (30, "segundos", 15, 300),
        };

    /// <summary>Todos con su valor inicial (el de antes de volverse configurables).</summary>
    internal static async Task SembrarMasConfigurablesAsync(SistemaEnviosDbContext db)
    {
        foreach (var (codigo, p) in MasConfigurables)
            db.ParametrosSistema.Add(Nuevo(codigo, p.Valor));
        await db.SaveChangesAsync();
    }

    /// <summary>Fija el valor (lo crea si no está). No valida el rango: eso lo prueba el servicio.</summary>
    internal static async Task FijarAsync(SistemaEnviosDbContext db, string codigo, int valor)
    {
        var parametro = await db.ParametrosSistema.FirstOrDefaultAsync(x => x.Codigo == codigo);
        if (parametro is null) db.ParametrosSistema.Add(Nuevo(codigo, valor));
        else parametro.Valor = valor;
        await db.SaveChangesAsync();
    }

    private static ParametroSistema Nuevo(string codigo, int valor)
    {
        var p = MasConfigurables[codigo];
        return new ParametroSistema
        {
            Codigo = codigo, Valor = valor, Unidad = p.Unidad, Minimo = p.Minimo, Maximo = p.Maximo, Descripcion = codigo
        };
    }
}
