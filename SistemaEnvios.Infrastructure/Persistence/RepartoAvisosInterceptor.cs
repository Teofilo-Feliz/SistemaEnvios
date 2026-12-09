using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Persistence;

/// <summary>
/// Reparte cada aviso nuevo de la campana según lo que el Global configuró en la sección
/// Notificaciones (TiposAviso / TiposAvisoDestino), al guardarlo. Los ~26 sitios que crean avisos
/// no saben nada de esto, y el que se agregue mañana queda cubierto igual.
/// </summary>
/// <remarks>
/// Solo mira las Notificacion en estado Added. Un "evento" es el conjunto de las que comparten
/// (Tipo, EnvioId, SolicitudViajeEmergenciaId) en el mismo guardado: el mismo aviso para varias áreas.
/// <list type="bullet">
/// <item>Tipo sin fila en la tabla (un aviso nuevo que se olvidó sembrar): pasa tal cual y queda una
/// advertencia en el log. Nunca se pierde un aviso por falta de configuración.</item>
/// <item>Tipo apagado (y no bloqueado): se quitan todas sus filas.</item>
/// <item>Área de origen apagada: se quitan sus filas. GLOBAL nunca se quita.</item>
/// <item>Área de origen encendida: no se toca. Si el código no la emitió en un caso concreto, sigue sin
/// emitirse (p. ej. el cambio de chofer en ruta, donde las alertas de custodia van solo a
/// Transportación porque la filial no entregó nada).</item>
/// <item>Área agregada (encendida, no de origen): una copia de la primera fila del evento, igual en todo
/// menos DestinatarioRol, si el evento no trae ya una fila para esa área.</item>
/// <item>Tipo activo que se queda sin ningún área: la primera fila pasa a GLOBAL. El Global ve todo
/// aviso que se crea; solo "Activo" apagado hace que no se cree.</item>
/// </list>
/// Con la siembra (todas las áreas de origen encendidas y ninguna agregada) no cambia nada.
/// Singleton sin estado propio: el pool arma las opciones una vez con el proveedor raíz, así que la
/// configuración se lee con el contexto que guarda (eventData.Context) y se recuerda un minuto en la
/// caché compartida; TiposAvisoService la invalida al guardar.
/// </remarks>
public sealed class RepartoAvisosInterceptor(IMemoryCache cache, ILogger<RepartoAvisosInterceptor> log) : SaveChangesInterceptor
{
    /// <summary>La clave de la configuración en la caché. TiposAvisoService la quita al guardar.</summary>
    public const string ClaveCache = "tipos-aviso";

    private const string RolGlobal = "GLOBAL";
    private const string RolFilial = "FILIAL";
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(1);

    // Un fallo de lectura (un corte de la base) se recuerda poco: lo bastante para no insistir en
    // cada guardado de una ráfaga, sin dejar un minuto entero de avisos sin lo configurado.
    private static readonly TimeSpan VigenciaSinConfiguracion = TimeSpan.FromSeconds(10);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } contexto)
        {
            var nuevas = Nuevas(contexto);
            if (nuevas.Count > 0) Repartir(contexto, nuevas, Configuracion(contexto));
        }
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } contexto)
        {
            var nuevas = Nuevas(contexto);
            if (nuevas.Count > 0) Repartir(contexto, nuevas, await ConfiguracionAsync(contexto, cancellationToken));
        }
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>Lo configurado de un tipo: si se crea y a qué áreas va.</summary>
    private sealed record Tipo(bool Activo, bool Bloqueado, bool AdmiteFilial, IReadOnlyList<Destino> Destinos);

    private sealed record Destino(string Rol, bool Activo, bool DeOrigen);

    private static List<EntityEntry<Notificacion>> Nuevas(DbContext contexto) =>
        [.. contexto.ChangeTracker.Entries<Notificacion>().Where(x => x.State == EntityState.Added)];

    private Dictionary<string, Tipo> Configuracion(DbContext contexto)
    {
        if (cache.TryGetValue(ClaveCache, out Dictionary<string, Tipo>? recordada) && recordada is not null) return recordada;
        try
        {
            var filas = contexto.Set<TipoAviso>().AsNoTracking().Include(x => x.Destinos).ToList();
            return Recordar(filas);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return SinConfiguracion(ex);
        }
    }

    private async Task<Dictionary<string, Tipo>> ConfiguracionAsync(DbContext contexto, CancellationToken ct)
    {
        if (cache.TryGetValue(ClaveCache, out Dictionary<string, Tipo>? recordada) && recordada is not null) return recordada;
        try
        {
            var filas = await contexto.Set<TipoAviso>().AsNoTracking().Include(x => x.Destinos).ToListAsync(ct);
            return Recordar(filas);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return SinConfiguracion(ex);
        }
    }

    private Dictionary<string, Tipo> Recordar(List<TipoAviso> filas)
    {
        var configuracion = filas.ToDictionary(
            x => x.Codigo,
            x => new Tipo(x.Activo, x.Bloqueado, x.AdmiteFilial,
                [.. x.Destinos.Select(d => new Destino(d.Rol, d.Activo, d.DeOrigen))]),
            StringComparer.OrdinalIgnoreCase);
        cache.Set(ClaveCache, configuracion, Vigencia);
        return configuracion;
    }

    /// <summary>
    /// Sin poder leer la tabla (p. ej. el código publicado antes que su script): los avisos pasan
    /// como antes, que es lo mismo que la siembra. Se recuerda <see cref="VigenciaSinConfiguracion"/>
    /// para no insistir en cada guardado.
    /// </summary>
    private Dictionary<string, Tipo> SinConfiguracion(Exception ex)
    {
        log.LogError(ex, "No se pudo leer la configuración de avisos (TiposAviso); los avisos se guardan como los emite el código.");
        var vacia = new Dictionary<string, Tipo>(StringComparer.OrdinalIgnoreCase);
        cache.Set(ClaveCache, vacia, VigenciaSinConfiguracion);
        return vacia;
    }

    /// <summary>
    /// Los eventos, cada uno con sus filas en el orden en que se agregaron. El id del envío (o de la
    /// solicitud) se lee del rastreador: si el envío es nuevo todavía no tiene id y sus filas
    /// comparten el temporal. Si un área se repite dentro del mismo (Tipo, envío, solicitud) son
    /// avisos distintos (p. ej. dos tickets rechazados del mismo envío al revisarlo entero): se
    /// separan por mensaje, para que cada uno tenga su copia.
    /// </summary>
    private static IEnumerable<List<EntityEntry<Notificacion>>> Eventos(List<EntityEntry<Notificacion>> nuevas)
    {
        var grupos = nuevas.GroupBy(x => (
            x.Entity.Tipo,
            Envio: x.Property(n => n.EnvioId).CurrentValue,
            Solicitud: x.Property(n => n.SolicitudViajeEmergenciaId).CurrentValue));
        foreach (var grupo in grupos)
        {
            var filas = grupo.ToList();
            var repiteArea = filas.Select(x => x.Entity.DestinatarioRol).Distinct(StringComparer.OrdinalIgnoreCase).Count() < filas.Count;
            if (!repiteArea)
                yield return filas;
            else
                foreach (var porMensaje in filas.GroupBy(x => x.Entity.Mensaje))
                    yield return porMensaje.ToList();
        }
    }

    private void Repartir(DbContext contexto, List<EntityEntry<Notificacion>> nuevas, Dictionary<string, Tipo> configuracion)
    {
        foreach (var filas in Eventos(nuevas))
        {
            var codigo = filas[0].Entity.Tipo;
            if (!configuracion.TryGetValue(codigo, out var tipo))
            {
                log.LogWarning("El aviso {Tipo} no está en TiposAviso: se guarda tal cual lo emite el código. Agréguelo a la tabla.",
                    codigo);
                continue;
            }

            if (!tipo.Activo && !tipo.Bloqueado)
            {
                foreach (var fila in filas) fila.State = EntityState.Detached;
                continue;
            }

            var primera = filas[0].Entity;
            var roles = filas.Select(x => x.Entity.DestinatarioRol).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Áreas de origen apagadas. GLOBAL no es una columna de la pantalla: nunca se quita. En
            // un bloqueado no se puede apagar el área que actúa; si la base lo dijera, se respeta el código.
            foreach (var fila in filas)
            {
                var destino = tipo.Destinos.FirstOrDefault(d =>
                    d.Rol.Equals(fila.Entity.DestinatarioRol, StringComparison.OrdinalIgnoreCase));
                if (destino is { DeOrigen: true, Activo: false } && !tipo.Bloqueado
                    && !destino.Rol.Equals(RolGlobal, StringComparison.OrdinalIgnoreCase))
                    fila.State = EntityState.Detached;
            }
            var quedanFilas = filas.Any(x => x.State == EntityState.Added);

            // Áreas agregadas: una copia, salvo que el evento ya traiga una fila para esa área.
            foreach (var destino in tipo.Destinos.Where(d => d.Activo && !d.DeOrigen))
            {
                if (roles.Contains(destino.Rol) || destino.Rol.Equals(RolGlobal, StringComparison.OrdinalIgnoreCase)) continue;
                // "Filial" es la filial del envío: sin envío no hay a quién.
                if (destino.Rol.Equals(RolFilial, StringComparison.OrdinalIgnoreCase)
                    && (!tipo.AdmiteFilial || (primera.EnvioId is null && primera.Envio is null))) continue;

                contexto.Set<Notificacion>().Add(new Notificacion
                {
                    EnvioId = primera.EnvioId,
                    Envio = primera.Envio,
                    SolicitudViajeEmergenciaId = primera.SolicitudViajeEmergenciaId,
                    SolicitudViajeEmergencia = primera.SolicitudViajeEmergencia,
                    Tipo = primera.Tipo,
                    Titulo = primera.Titulo,
                    Mensaje = primera.Mensaje,
                    DestinatarioRol = destino.Rol,
                    DestinatarioUsuarioId = primera.DestinatarioUsuarioId,
                    FechaCreacion = primera.FechaCreacion
                });
                roles.Add(destino.Rol);
                quedanFilas = true;
            }

            // Activo pero sin ningún área (todas las de origen apagadas y ninguna agregada): el Global
            // ve todo aviso que se crea (diseño §4.1), así que el aviso queda una vez, para él. La
            // primera fila sirve: mismo aviso, solo cambia a quién va.
            if (!quedanFilas)
            {
                filas[0].Entity.DestinatarioRol = RolGlobal;
                filas[0].State = EntityState.Added;
            }
        }
    }
}
