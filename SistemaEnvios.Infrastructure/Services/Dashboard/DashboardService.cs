using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Dashboard;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Dashboard;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Equipos;

namespace SistemaEnvios.Infrastructure.Services.Dashboard;

public sealed class DashboardService(
    SistemaEnviosDbContext db,
    IAlcanceEnvios alcance,
    IUserContext usuario,
    SemaforoEtapaService semaforos) : IDashboardService
{
    /// <summary>
    /// Suma a cada tarjeta de etapa cuántos de sus envíos están en atención y cuántos atrasados
    /// (sección Tiempos por etapa), sobre los mismos envíos que contó el total.
    /// </summary>
    private async Task<List<DashboardEtapaPoint>> ConSemaforoAsync(
        IQueryable<Envio> envios, List<DashboardEtapaPoint> porEtapa, CancellationToken cancellationToken)
    {
        var conteos = await semaforos.ContarAsync(envios, cancellationToken);
        if (conteos.Count == 0) return porEtapa;
        return [.. porEtapa.Select(p => conteos.TryGetValue((p.Codigo, p.Direccion), out var c)
            ? p with { Atencion = c.Atencion, Atrasados = c.Atrasados }
            : p)];
    }

    /// <summary>
    /// Todo sale del filtro de alcance, así que una filial cuenta solo lo suyo sin que este
    /// método sepa nada de filiales: la regla vive en un único sitio.
    /// </summary>
    public async Task<Result<DashboardFilialResponse>> ObtenerFilialAsync(CancellationToken cancellationToken = default)
    {
        if (await alcance.ResolverPerfilAsync(cancellationToken) != PerfilAlcance.Filial)
            return Result<DashboardFilialResponse>.Failure(
                "Este tablero es de las filiales; su usuario no pertenece a una.", ErrorType.Forbidden);

        var mapeada = await alcance.VerificarFilialMapeadaAsync(cancellationToken);
        if (mapeada.IsFailure)
            return Result<DashboardFilialResponse>.Failure(mapeada.Error!, mapeada.ErrorType);

        var filialId = usuario.AffiliateId!.Value;
        var filial = await db.Ubicaciones.AsNoTracking()
            .Where(x => x.FilialExternaId == filialId)
            .Select(x => new { x.UbicacionId, x.Nombre })
            .FirstAsync(cancellationToken);

        var envios = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken);
        var porEtapa = await envios
            .GroupBy(x => new { x.EstadoEnvio.Codigo, x.EstadoEnvio.Nombre, x.Direccion })
            .Select(g => new DashboardEtapaPoint(g.Key.Codigo, g.Key.Nombre, (int)g.Key.Direccion, g.Count()))
            .ToListAsync(cancellationToken);
        porEtapa = await ConSemaforoAsync(envios, porEtapa, cancellationToken);

        // Lo que está físicamente en la filial: lo que ya va con el chofer no cuenta, aunque su
        // ubicación siga siendo esta; lo que ya llegó sí, aunque falte recibirlo.
        var equiposEnFilial = await db.Equipos.AsNoTracking()
            .Where(PresenciaDeEquipos.FisicamenteEn(db, filial.UbicacionId))
            .CountAsync(cancellationToken);

        // Casos abiertos de la filial: equipos que salieron y todavía no han vuelto. El que espera
        // al chofer ya tiene caso, pero sigue en el local: no cuenta como fuera (PresenciaDeEquipos).
        var salieron = db.Equipos.Where(PresenciaDeEquipos.FueraDeSuFilial(db));
        var abiertos = db.EnvioEquipos.AsNoTracking().Where(x =>
            x.EnvioEquipoOrigenId == null &&
            x.FechaCierreCaso == null &&
            salieron.Any(e => e.EquipoId == x.EquipoId) &&
            (x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                ? x.Envio.UbicacionOrigenId
                : x.Envio.UbicacionDestinoId) == filial.UbicacionId);

        var equiposFuera = await abiertos.CountAsync(cancellationToken);
        var masAntiguo = await abiertos
            .OrderBy(x => x.FechaCreacion)
            .Select(x => (DateTime?)x.FechaCreacion)
            .FirstOrDefaultAsync(cancellationToken);

        return Result<DashboardFilialResponse>.Success(new(
            filial.Nombre,
            [.. porEtapa.OrderByDescending(x => x.Total)],
            equiposEnFilial,
            equiposFuera,
            masAntiguo is null ? 0 : (int)(DateTime.UtcNow - masAntiguo.Value).TotalDays));
    }

    public async Task<Result<DashboardTransportacionResponse>> ObtenerTransportacionAsync(CancellationToken cancellationToken = default)
    {
        var envios = await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken);
        // Sin el privado, que no pasa por Transportación: el alcance de Transportación ya lo saca,
        // pero el Global y Tecnología lo veían contado aquí y no en la lista. Se deja el que aún no
        // tiene transporte: el que Tecnología despacha espera a que Transportación le asigne chofer.
        var enEtapas = envios.Where(x => EstadoEnvioCodigos.EtapasTransportacion.Contains(x.EstadoEnvio.Codigo)
            && (x.Transporte == null || x.Transporte.TipoTransporte.Estrategia != EstrategiaTransporteEnum.EntregaDirectaTecnologia));

        var porEtapa = await enEtapas
            .GroupBy(x => new { x.EstadoEnvio.Codigo, x.EstadoEnvio.Nombre, x.Direccion })
            .Select(g => new DashboardEtapaPoint(g.Key.Codigo, g.Key.Nombre, (int)g.Key.Direccion, g.Count()))
            .ToListAsync(cancellationToken);
        porEtapa = await ConSemaforoAsync(enEtapas, porEtapa, cancellationToken);

        var porTipo = await enEtapas
            .GroupBy(x => x.Transporte == null ? "Sin transporte" : x.Transporte.TipoTransporte.Nombre)
            .Select(g => new DashboardLabelValue(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        return Result<DashboardTransportacionResponse>.Success(new(
            [.. porEtapa.OrderByDescending(x => x.Total)],
            [.. porTipo.OrderByDescending(x => x.Total)],
            porEtapa.Sum(x => x.Total)));
    }

    public async Task<Result<DashboardResponse>> ObtenerAsync(
        int meses = 12, string? vista = null, string? modulo = null, CancellationToken cancellationToken = default)
    {
        meses = Math.Clamp(meses, 1, 24);
        var desde = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-(meses - 1));
        // Primero el alcance del perfil; las pestañas y el módulo solo achican lo que ya ve.
        var envios = FiltroTablero.Aplicar(
            await alcance.FiltrarAsync(db.Envios.AsNoTracking(), cancellationToken), vista, modulo, usuario.UserId);
        var enAlcance = envios.Select(x => x.EnvioId);

        // El catálogo de estados es pequeño: se lee una vez y las etapas se traducen a sus ids. Así
        // los conteos filtran por EstadoEnvioId (columna indexada de Envios) sin unir EstadosEnvio.
        var catalogo = await db.EstadosEnvio.AsNoTracking()
            .Select(x => new { x.EstadoEnvioId, x.Codigo, x.EsFinal })
            .ToListAsync(cancellationToken);
        var estados = catalogo.ToDictionary(x => x.EstadoEnvioId, x => x.Codigo);
        int[] Ids(params string[] codigos) => [.. catalogo.Where(x => codigos.Contains(x.Codigo)).Select(x => x.EstadoEnvioId)];
        // Los códigos viajan también en cada mosaico, para que la pantalla abra Envíos filtrada.
        string[] codigosEnTransito = [EstadoEnvioCodigos.EnTransito];
        string[] codigosPendientes = [EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.EnEsperaDeTecnologia,
            EstadoEnvioCodigos.PendienteRecepcionTransportacion, EstadoEnvioCodigos.RecibidoPorTransportacion,
            EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTramiteArchivo];
        string[] codigosRecibidos = [EstadoEnvioCodigos.RecibidoPorTecnologia, EstadoEnvioCodigos.RecibidoEnFilial,
            EstadoEnvioCodigos.RecepcionValidadaEnFilial];
        string[] codigosEnRevision = [EstadoEnvioCodigos.EnProcesoDeRevision];
        string[] codigosFinales = [.. catalogo.Where(x => x.EsFinal).Select(x => x.Codigo)];
        var enTransito = Ids(codigosEnTransito);
        var pendientes = Ids(codigosPendientes);
        var recibidos = Ids(codigosRecibidos);
        var recibidosPorMes = Ids(EstadoEnvioCodigos.RecibidoPorTecnologia, EstadoEnvioCodigos.RecibidoEnFilial);
        var enRevision = Ids(codigosEnRevision);
        var finales = Ids(codigosFinales);

        // Antes eran siete COUNT, un viaje a la base cada uno: ahora es un solo recorrido con
        // conteos condicionales (COUNT(CASE ...)). Sin envíos en alcance no vuelve ninguna fila.
        var conteos = await envios
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                EnTransito = g.Count(x => enTransito.Contains(x.EstadoEnvioId)),
                Pendientes = g.Count(x => pendientes.Contains(x.EstadoEnvioId)),
                Recibidos = g.Count(x => recibidos.Contains(x.EstadoEnvioId)),
                EnRevision = g.Count(x => enRevision.Contains(x.EstadoEnvioId)),
                Cerrados = g.Count(x => finales.Contains(x.EstadoEnvioId)),
            })
            .FirstOrDefaultAsync(cancellationToken);
        var resumen = new DashboardSummary(
            conteos?.Total ?? 0,
            conteos?.EnTransito ?? 0,
            await db.Incidencias.CountAsync(x => enAlcance.Contains(x.EnvioId), cancellationToken),
            conteos?.Pendientes ?? 0,
            conteos?.Recibidos ?? 0,
            conteos?.EnRevision ?? 0,
            conteos?.Cerrados ?? 0);

        IReadOnlyCollection<DashboardIndicador> indicadores;
        if (FiltroTablero.Modulo(modulo) == FiltroTablero.ModuloEquipos)
        {
            // Equipos cuenta equipos dentro de los envíos, no envíos. Conteos sueltos y simples:
            // SQL Server no deja agregar sobre una subconsulta (un Any dentro del COUNT).
            var equipos = db.EnvioEquipos.AsNoTracking().Where(x => enAlcance.Contains(x.EnvioId));
            int[] abiertos = [.. catalogo.Where(x => !x.EsFinal).Select(x => x.EstadoEnvioId)];
            indicadores =
            [
                new("equipos", "Equipos en envíos", await equipos.CountAsync(cancellationToken), []),
                new("equiposEnTransito", "Equipos en tránsito",
                    await equipos.CountAsync(x => enTransito.Contains(x.Envio.EstadoEnvioId), cancellationToken), codigosEnTransito),
                new("equiposConIncidencia", "Equipos con incidencia",
                    await db.Incidencias.AsNoTracking()
                        .Where(x => x.EnvioEquipoId != null && enAlcance.Contains(x.EnvioId))
                        .Select(x => x.EnvioEquipoId).Distinct().CountAsync(cancellationToken), []),
                new("equiposPendientes", "Equipos por recibir",
                    await equipos.CountAsync(x => pendientes.Contains(x.Envio.EstadoEnvioId), cancellationToken), codigosPendientes),
                new("equiposRecibidos", "Equipos recibidos",
                    await equipos.CountAsync(x => x.RecepcionEquipo != null, cancellationToken), codigosRecibidos),
                new("equiposEnRevision", "Equipos en revisión",
                    await equipos.CountAsync(x => enRevision.Contains(x.Envio.EstadoEnvioId), cancellationToken), codigosEnRevision),
                new("equiposAbiertos", "Equipos en envíos abiertos",
                    await equipos.CountAsync(x => abiertos.Contains(x.Envio.EstadoEnvioId), cancellationToken), []),
            ];
        }
        else
        {
            indicadores =
            [
                new("total", "Total de envíos", resumen.TotalEnvios, []),
                new("enTransito", "En tránsito", resumen.EnTransito, codigosEnTransito),
                new("incidencias", "Incidencias", resumen.Incidencias, []),
                new("pendientes", "Pendientes de recepción", resumen.PendientesRecepcion, codigosPendientes),
                new("recibidos", "Recibidos", resumen.Recibidos, codigosRecibidos),
                new("enRevision", "En revisión", resumen.EnRevision, codigosEnRevision),
                new("cerrados", "Cerrados", resumen.Cerrados, codigosFinales),
            ];
        }

        // Se agrupa en la base por mes y estado: viajan unas decenas de filas, no un envío por fila.
        var recientes = await envios.Where(x => x.FechaCreacion >= desde)
            .GroupBy(x => new { x.FechaCreacion.Year, x.FechaCreacion.Month, x.EstadoEnvioId })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.EstadoEnvioId, Total = g.Count() })
            .ToListAsync(cancellationToken);
        int Contar(DateTime mes, Func<int, bool> estado) =>
            recientes.Where(x => x.Year == mes.Year && x.Month == mes.Month && estado(x.EstadoEnvioId)).Sum(x => x.Total);
        var evolution = Enumerable.Range(0, meses).Select(offset => desde.AddMonths(offset))
            .Select(mes => new DashboardPeriodPoint(
                mes.ToString("yyyy-MM"),
                Contar(mes, _ => true),
                Contar(mes, enTransito.Contains),
                Contar(mes, recibidosPorMes.Contains),
                Contar(mes, finales.Contains)))
            .ToArray();
        var statusByMonth = recientes
            .GroupBy(x => new { Month = new DateTime(x.Year, x.Month, 1).ToString("yyyy-MM"), x.EstadoEnvioId })
            .Select(group => new DashboardStatusPoint(group.Key.Month, estados[group.Key.EstadoEnvioId], group.Sum(x => x.Total)))
            .ToArray();
        var byOriginRows = await envios
            .GroupBy(x => x.UbicacionOrigen.Nombre)
            .Select(group => new { Label = group.Key, Total = group.Count() })
            .OrderByDescending(x => x.Total)
            .Take(10)
            .ToListAsync(cancellationToken);
        var byOrigin = byOriginRows.Select(x => new DashboardLabelValue(x.Label, x.Total)).ToArray();

        var byTypeRows = await db.EnvioEquipos
            .AsNoTracking()
            .Where(x => enAlcance.Contains(x.EnvioId))
            .GroupBy(x => x.Equipo.TipoEquipo.Nombre)
            .Select(group => new { Label = group.Key, Total = group.Count() })
            .OrderByDescending(x => x.Total)
            .Take(10)
            .ToListAsync(cancellationToken);
        var byType = byTypeRows.Select(x => new DashboardLabelValue(x.Label, x.Total)).ToArray();

        var ultimosRows = await envios
            .OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.EnvioId)
            .Take(5)
            .Select(x => new { x.EnvioId, x.NumeroEnvio, x.EstadoEnvioId, x.FechaCreacion })
            .ToListAsync(cancellationToken);
        var ultimos = ultimosRows
            .Select(x => new DashboardUltimoEnvio(x.EnvioId, x.NumeroEnvio, estados[x.EstadoEnvioId], x.FechaCreacion))
            .ToArray();
        return Result<DashboardResponse>.Success(new DashboardResponse(resumen, evolution, statusByMonth, byOrigin, byType, indicadores, ultimos));
    }
}
