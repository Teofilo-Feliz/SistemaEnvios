using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Una fila del historial de Configuración, venga de ParametrosSistemaHistorial (tiempos e
/// interruptor de GLPI) o de CambiosConfiguracion (todo lo demás). Las columnas que no aplican a
/// un origen van en null; el texto legible se arma después, solo para la página pedida.
/// </summary>
public sealed class FilaHistorialConfiguracion
{
    public long Id { get; init; }
    public string? Codigo { get; init; }
    public string Seccion { get; init; } = "";
    public string? Elemento { get; init; }
    public string? Anterior { get; init; }
    public string? Nuevo { get; init; }
    public int? NumeroAnterior { get; init; }
    public int? NumeroNuevo { get; init; }
    public DateTime Fecha { get; init; }
    public Guid UsuarioId { get; init; }
}

/// <summary>
/// El historial de las dos tablas en una sola consulta (UNION ALL): la base ordena, cuenta y
/// entrega solo la página pedida. Antes se traían a memoria las primeras N filas de cada tabla y
/// se mezclaban aquí, y una página avanzada leía mucho más de lo que mostraba.
/// </summary>
public static class ConsultaHistorialConfiguracion
{
    public static IQueryable<FilaHistorialConfiguracion> Construir(SistemaEnviosDbContext db, string? seccion)
    {
        var codigosGlpi = ParametrosSistemaCodigos.DeGlpi;
        var codigosQr = ParametrosSistemaCodigos.DeCodigosQr;
        var codigosLimites = ParametrosSistemaCodigos.DeLimites;
        var codigosNotificaciones = ParametrosSistemaCodigos.DeNotificaciones;
        var codigosPlanDiario = ParametrosSistemaCodigos.DePlanDiario;

        // Lo que no es de GLPI, de los códigos QR, de Límites, de Notificaciones ni del Plan del día es una alerta,
        // incluido el historial del parámetro en horas que los tres vencimientos reemplazaron
        // (20261202_CodigosQrConfigurables.sql): se dejó tal cual.
        var parametros = db.ParametrosSistemaHistorial
            .Select(x => new FilaHistorialConfiguracion
            {
                Id = x.ParametroSistemaHistorialId,
                Codigo = x.Codigo,
                Seccion = codigosGlpi.Contains(x.Codigo) ? SeccionesConfiguracion.Glpi
                    : codigosQr.Contains(x.Codigo) ? SeccionesConfiguracion.CodigosQr
                    : codigosLimites.Contains(x.Codigo) ? SeccionesConfiguracion.Limites
                    : codigosNotificaciones.Contains(x.Codigo) ? SeccionesConfiguracion.Notificaciones
                    : codigosPlanDiario.Contains(x.Codigo) ? SeccionesConfiguracion.PlanDiario
                    : SeccionesConfiguracion.Alertas,
                Elemento = null,
                Anterior = null,
                Nuevo = null,
                NumeroAnterior = x.ValorAnterior,
                NumeroNuevo = x.ValorNuevo,
                Fecha = x.Fecha,
                UsuarioId = x.UsuarioId
            });

        var cambios = db.CambiosConfiguracion
            .Select(x => new FilaHistorialConfiguracion
            {
                Id = x.CambioConfiguracionId,
                Codigo = null,
                Seccion = x.Seccion,
                Elemento = x.Elemento,
                Anterior = x.ValorAnterior,
                Nuevo = x.ValorNuevo,
                NumeroAnterior = null,
                NumeroNuevo = null,
                Fecha = x.Fecha,
                UsuarioId = x.UsuarioId
            });

        var todas = parametros.Concat(cambios);
        return seccion is null ? todas : todas.Where(x => x.Seccion == seccion);
    }
}
