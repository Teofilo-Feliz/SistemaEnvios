using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Monitor de custodia: los eventos de EventosCustodia con filtros, unos indicadores para el
/// día, el CSV y la línea de tiempo de un envío. Solo lee.
/// </summary>
public sealed class MonitorCustodiaService(
    SistemaEnviosDbContext db,
    IAlcanceEnvios alcance,
    INotificacionService notificaciones,
    TimeProvider reloj) : IMonitorCustodiaService
{
    public const int RangoMaximoDias = 92;
    public const int MaximoExportacion = 50_000;

    private static readonly string[] Columnas =
        ["Fecha", "Envío", "Evento", "Chofer asignado", "Usuario", "Origen", "Destino", "Latitud", "Longitud", "Observaciones"];

    public async Task<Result<PaginaResponse<EventoCustodiaResponse>>> ConsultarEventosAsync(
        ConsultarEventosCustodiaRequest request, CancellationToken ct = default)
    {
        var filtrado = await FiltrarAsync(request, ct);
        if (filtrado.IsFailure)
            return Result<PaginaResponse<EventoCustodiaResponse>>.Failure(filtrado.Error!, filtrado.ErrorType);
        var q = filtrado.Value!.Consulta;

        var total = await q.CountAsync(ct);
        var filas = await Ordenar(q).Skip(request.Salto).Take(request.TamanoNormalizado).Select(Proyeccion).ToListAsync(ct);
        var items = await ConUsuariosAsync(filas, ct);
        return Result<PaginaResponse<EventoCustodiaResponse>>.Success(PaginaResponse<EventoCustodiaResponse>.Crear(items, request, total));
    }

    public async Task<Result<IndicadoresCustodiaResponse>> ObtenerIndicadoresAsync(CancellationToken ct = default)
    {
        var alcanzados = await EnviosAsync(ct);
        if (alcanzados.IsFailure) return Result<IndicadoresCustodiaResponse>.Failure(alcanzados.Error!, alcanzados.ErrorType);
        var ids = alcanzados.Value!.Custodia.Select(x => x.EnvioId);

        var inicioHoy = InicioDelDiaUtc(HoyRd());
        var finHoy = inicioHoy.AddDays(1);
        var eventosDeHoy = db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Fecha >= inicioHoy && x.Fecha < finHoy);

        var escaneados = await db.AsignacionesChofer.AsNoTracking().CountAsync(a => ids.Contains(a.EnvioId)
            && a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Pendiente && a.FechaPrimerEscaneo != null, ct);
        var noAutorizados = await eventosDeHoy.CountAsync(x => x.Tipo == TiposEventoCustodia.EscaneoNoAutorizado, ct);
        var retiros = await eventosDeHoy.CountAsync(x => x.Tipo == TiposEventoCustodia.RetiroDeclarado, ct);

        // Las de custodia que muestra la campana: un solo criterio de "abierta" en todo el sistema.
        // Solo las de custodia: el "envío por retirar" de Tecnología no es una alerta.
        // Una consulta para todos los tipos (antes, una por tipo).
        var alertas = await notificaciones.ContarMiasPendientesAsync(AlertasDeCustodia, ct);

        var aCargo = await db.AsignacionesChofer.AsNoTracking()
            // A cargo: la confirmada activa, y la del anterior en un cambio en ruta pendiente.
            .Where(a => ids.Contains(a.EnvioId)
                && ((a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
                    || (a.Resultado == ResultadoAsignacionChoferEnum.Reemplazada && a.FechaFin == null)))
            .GroupBy(a => new { a.ChoferInternoId, a.ChoferInterno.NombreCompleto })
            .Select(g => new { g.Key.ChoferInternoId, g.Key.NombreCompleto, Envios = g.Count() })
            .ToListAsync(ct);
        var choferIds = aCargo.Select(x => (int?)x.ChoferInternoId).ToList();
        var ultimos = await db.EventosCustodia.AsNoTracking()
            .Where(x => x.ChoferInternoId != null && choferIds.Contains(x.ChoferInternoId) && ids.Contains(x.EnvioId))
            .GroupBy(x => x.ChoferInternoId!.Value)
            .Select(g => new { ChoferInternoId = g.Key, Ultimo = g.Max(x => x.Fecha) })
            .ToDictionaryAsync(x => x.ChoferInternoId, x => x.Ultimo, ct);

        var choferes = aCargo
            .Select(x => new ChoferConEnvios(x.ChoferInternoId, x.NombreCompleto, x.Envios,
                ultimos.TryGetValue(x.ChoferInternoId, out var u) ? u : null))
            .OrderByDescending(x => x.Envios).ThenBy(x => x.NombreCompleto)
            .ToList();

        return Result<IndicadoresCustodiaResponse>.Success(new IndicadoresCustodiaResponse(
            escaneados, noAutorizados, retiros, alertas, choferes));
    }

    public async Task<Result<ArchivoCsv>> ExportarAsync(ConsultarEventosCustodiaRequest request, CancellationToken ct = default)
    {
        var filtrado = await FiltrarAsync(request, ct);
        if (filtrado.IsFailure) return Result<ArchivoCsv>.Failure(filtrado.Error!, filtrado.ErrorType);
        var (q, desde, hasta) = filtrado.Value!;

        if (await q.CountAsync(ct) > MaximoExportacion)
            return Result<ArchivoCsv>.Failure("Hay más de 50 000 eventos; reduce el rango de fechas.", ErrorType.Validation);

        var filas = await ConUsuariosAsync(await Ordenar(q).Select(Proyeccion).ToListAsync(ct), ct);

        var csv = new StringBuilder();
        csv.Append(string.Join(',', Columnas)).Append("\r\n");
        foreach (var f in filas)
        {
            string[] celdas =
            [
                (f.Fecha + DiaRd.Desfase).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Texto(f.NumeroEnvio), Texto(f.Titulo), Texto(f.NombreChofer), Texto(f.Usuario),
                Texto(f.Origen), Texto(f.Destino),
                f.Latitud?.ToString(CultureInfo.InvariantCulture) ?? "",
                f.Longitud?.ToString(CultureInfo.InvariantCulture) ?? "",
                Texto(f.Observaciones)
            ];
            csv.Append(string.Join(',', celdas)).Append("\r\n");
        }

        // Con BOM: sin él, Excel abre el UTF-8 como ANSI y rompe los acentos.
        var contenido = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return Result<ArchivoCsv>.Success(new ArchivoCsv($"custodia_{desde:yyyy-MM-dd}_{hasta:yyyy-MM-dd}.csv", contenido));
    }

    public async Task<Result<IReadOnlyList<LineaDeTiempoItem>>> ObtenerLineaDeTiempoAsync(int envioId, CancellationToken ct = default)
    {
        var alcanzados = await EnviosAsync(ct);
        if (alcanzados.IsFailure) return Result<IReadOnlyList<LineaDeTiempoItem>>.Failure(alcanzados.Error!, alcanzados.ErrorType);
        // Mismo 403 exista o no el envío: los números son correlativos y no hay por qué confirmar cuáles existen.
        if (!await alcanzados.Value!.Custodia.AnyAsync(x => x.EnvioId == envioId, ct))
            return Result<IReadOnlyList<LineaDeTiempoItem>>.Failure("No tiene acceso a este envío.", ErrorType.Forbidden);
        // Fuera de su alcance normal (p. ej. Transportación con un envío que ya llegó) solo ve la
        // custodia: los estados son la historia completa, la misma que el detalle no le muestra.
        var completo = await alcanzados.Value.Completo.AnyAsync(x => x.EnvioId == envioId, ct);

        // Cada paso con el nombre que su estado tenía entonces, no el de hoy.
        var estados = !completo ? [] : await db.HistorialEstadosEnvio.AsNoTracking().Where(x => x.EnvioId == envioId)
            .Select(x => new { x.HistorialEstadoEnvioId, x.Fecha, x.EstadoEnvio.Codigo, Nombre = x.NombreEstado ?? x.EstadoEnvio.Nombre, UsuarioId = (Guid?)x.UsuarioId, x.Observaciones })
            .ToListAsync(ct);
        var eventos = await db.EventosCustodia.AsNoTracking().Where(x => x.EnvioId == envioId)
            .Select(x => new
            {
                x.EventoCustodiaId, x.Fecha, x.Tipo, x.UsuarioId, x.Observaciones, x.Latitud, x.Longitud,
                NombreChofer = x.ChoferInterno != null ? x.ChoferInterno.NombreCompleto
                    : x.Asignacion != null ? x.Asignacion.ChoferInterno.NombreCompleto : null,
                // El vehículo es del tramo: un evento sin asignación no lo tiene.
                PlacaVehiculo = x.Asignacion != null ? x.Asignacion.PlacaVehiculoAlMomento : null,
                Vehiculo = x.Asignacion != null && x.Asignacion.VehiculoId != null
                    ? x.Asignacion.Vehiculo!.Marca + " " + x.Asignacion.Vehiculo.Modelo : null,
            })
            .ToListAsync(ct);
        var nombres = await NombresAsync(estados.Select(x => x.UsuarioId).Concat(eventos.Select(x => x.UsuarioId)), ct);

        var items = estados
            .Select(x => (Orden: 0, Id: (long)x.HistorialEstadoEnvioId,
                Item: new LineaDeTiempoItem(x.Fecha, "ESTADO", x.Codigo, x.Nombre, NombreDe(x.UsuarioId, nombres), x.Observaciones)))
            .Concat(eventos.Select(x => (Orden: 1, Id: x.EventoCustodiaId,
                Item: new LineaDeTiempoItem(x.Fecha, "EVENTO", x.Tipo, TiposEventoCustodia.Titulo(x.Tipo), NombreDe(x.UsuarioId, nombres), x.Observaciones,
                    x.NombreChofer, x.Latitud, x.Longitud, x.PlacaVehiculo, x.Vehiculo))))
            // A igual fecha, primero el estado: el evento lo explica, no lo precede.
            .OrderBy(x => x.Item.Fecha).ThenBy(x => x.Orden).ThenBy(x => x.Id)
            .Select(x => x.Item)
            .ToList();
        return Result<IReadOnlyList<LineaDeTiempoItem>>.Success(items);
    }

    // --- Alcance y filtros ---

    /// <summary>
    /// <c>Completo</c>: los envíos que el usuario ve en todo el sistema (FiltrarAsync).
    /// <c>Custodia</c>: aquellos cuya custodia puede auditar; para Transportación, además, todo lo
    /// del transporte institucional, no solo lo que hoy está en su bandeja: un envío que ya llegó
    /// sigue teniendo la historia de quién lo llevó.
    /// </summary>
    private sealed record Alcance(IQueryable<Envio> Custodia, IQueryable<Envio> Completo);

    private async Task<Result<Alcance>> EnviosAsync(CancellationToken ct)
    {
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil is not (PerfilAlcance.Global or PerfilAlcance.Tecnologia or PerfilAlcance.Transportacion or PerfilAlcance.Filial))
            return Result<Alcance>.Failure("El monitor de custodia no está disponible para su perfil.", ErrorType.Forbidden);

        var completo = await alcance.FiltrarAsync(db.Envios, ct);
        if (perfil != PerfilAlcance.Transportacion) return Result<Alcance>.Success(new Alcance(completo, completo));

        var visibles = completo.Select(x => x.EnvioId);
        var custodia = db.Envios.Where(x => visibles.Contains(x.EnvioId)
            || (x.Transporte != null && x.Transporte.TipoTransporte.Estrategia == EstrategiaTransporteEnum.TransportacionInstitucional));
        return Result<Alcance>.Success(new Alcance(custodia, completo));
    }

    private static readonly string[] AlertasDeCustodia =
    [
        AvisosDeCustodia.TipoEscaneoSinConfirmar, AvisosDeCustodia.TipoQrVencido, AvisosDeCustodia.TipoRecepcionPendiente,
        AvisosDeCustodia.TipoIncidenciaEnRuta, AvisosDeCustodia.TipoFaltanteEnCambio, AvisosDeCustodia.TipoSedeSinConfirmar
    ];

    private sealed record Filtrado(IQueryable<EventoCustodia> Consulta, DateTime Desde, DateTime Hasta);

    private async Task<Result<Filtrado>> FiltrarAsync(ConsultarEventosCustodiaRequest r, CancellationToken ct)
    {
        var alcanzados = await EnviosAsync(ct);
        if (alcanzados.IsFailure) return Result<Filtrado>.Failure(alcanzados.Error!, alcanzados.ErrorType);

        // Por defecto, los últimos DIAS_HISTORIAL_POR_DEFECTO días contando hoy (Configuración → Límites
        // de operación; 7 si falta).
        var dias = await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto,
            ParametrosSistemaPorOmision.DiasHistorialPorDefecto, ct);
        var hasta = (r.Hasta ?? HoyRd()).Date;
        var desde = (r.Desde ?? hasta.AddDays(-(dias - 1))).Date;
        // Fechas absurdas (año 9999) harían fallar AddDays con un 500.
        if (desde.Year < 2000 || hasta > HoyRd().AddYears(1))
            return Result<Filtrado>.Failure("Revise las fechas: están fuera del rango permitido.", ErrorType.Validation);
        if (desde > hasta)
            return Result<Filtrado>.Failure("La fecha desde no puede ser posterior a la fecha hasta.", ErrorType.Validation);
        if ((hasta - desde).TotalDays + 1 > RangoMaximoDias)
            return Result<Filtrado>.Failure("El rango máximo es de 92 días.", ErrorType.Validation);

        var ids = alcanzados.Value!.Custodia.Select(x => x.EnvioId);
        var inicio = InicioDelDiaUtc(desde);
        var fin = InicioDelDiaUtc(hasta.AddDays(1));
        var q = db.EventosCustodia.AsNoTracking().Where(x => ids.Contains(x.EnvioId) && x.Fecha >= inicio && x.Fecha < fin);

        if (r.UbicacionId is int ubicacion)
            q = q.Where(x => x.Envio.UbicacionOrigenId == ubicacion || x.Envio.UbicacionDestinoId == ubicacion);
        if (r.ChoferInternoId is int chofer)
            q = q.Where(x => x.ChoferInternoId == chofer
                || (x.ChoferInternoId == null && x.Asignacion != null && x.Asignacion.ChoferInternoId == chofer));
        if (!string.IsNullOrWhiteSpace(r.Tipo))
        {
            var tipo = r.Tipo.Trim().ToUpperInvariant();
            q = q.Where(x => x.Tipo == tipo);
        }
        if (!string.IsNullOrWhiteSpace(r.NumeroEnvio))
        {
            var numero = r.NumeroEnvio.Trim();
            q = q.Where(x => x.Envio.NumeroEnvio.Contains(numero));
        }
        return Result<Filtrado>.Success(new Filtrado(q, desde, hasta));
    }

    private static IQueryable<EventoCustodia> Ordenar(IQueryable<EventoCustodia> q) =>
        q.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.EventoCustodiaId);

    // --- Proyección y nombres ---

    private sealed record Fila(
        long EventoCustodiaId, DateTime Fecha, int EnvioId, string NumeroEnvio, string Tipo, string? NombreChofer,
        Guid? UsuarioId, string Origen, string Destino, decimal? Latitud, decimal? Longitud, string? Observaciones);

    private static readonly System.Linq.Expressions.Expression<Func<EventoCustodia, Fila>> Proyeccion = x => new Fila(
        x.EventoCustodiaId, x.Fecha, x.EnvioId, x.Envio.NumeroEnvio, x.Tipo,
        x.ChoferInterno != null ? x.ChoferInterno.NombreCompleto
            : x.Asignacion != null ? x.Asignacion.ChoferInterno.NombreCompleto : null,
        x.UsuarioId, x.Envio.UbicacionOrigen.Nombre, x.Envio.UbicacionDestino.Nombre,
        x.Latitud, x.Longitud, x.Observaciones);

    private async Task<List<EventoCustodiaResponse>> ConUsuariosAsync(List<Fila> filas, CancellationToken ct)
    {
        var nombres = await NombresAsync(filas.Select(x => x.UsuarioId), ct);
        return filas.Select(x => new EventoCustodiaResponse(x.EventoCustodiaId, x.Fecha, x.EnvioId, x.NumeroEnvio, x.Tipo,
            TiposEventoCustodia.Titulo(x.Tipo), x.NombreChofer, NombreDe(x.UsuarioId, nombres),
            x.Origen, x.Destino, x.Latitud, x.Longitud, x.Observaciones)).ToList();
    }

    private async Task<Dictionary<Guid, string>> NombresAsync(IEnumerable<Guid?> usuarios, CancellationToken ct)
    {
        var ids = usuarios.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0) return [];
        // En lotes: un CSV de 50 000 filas puede traer muchos usuarios, y SQL Server limita los parámetros.
        var nombres = new Dictionary<Guid, string>();
        foreach (var lote in ids.Chunk(1000))
            foreach (var u in await db.UsuariosReferencia.AsNoTracking().Where(x => lote.Contains(x.UsuarioExternoId))
                         .Select(x => new { x.UsuarioExternoId, x.NombreCompleto }).ToListAsync(ct))
                nombres[u.UsuarioExternoId] = u.NombreCompleto;
        return nombres;
    }

    /// <summary>
    /// "Sistema" si lo generó el sistema; el nombre si se conoce; si no (por ejemplo, alguien
    /// que intentó escanear y nunca entró a este sistema), el inicio de su identificador.
    /// </summary>
    private static string NombreDe(Guid? usuarioId, IReadOnlyDictionary<Guid, string> nombres) => usuarioId switch
    {
        null => "Sistema",
        Guid id when nombres.TryGetValue(id, out var nombre) => nombre,
        Guid id => $"Usuario {id.ToString("N")[..8]}"
    };

    // --- Fechas ---

    // El día de RD (UTC−4, sin horario de verano) lo cuenta DiaRd, igual que el plan del día.
    private DateTime HoyRd() => DiaRd.Hoy(reloj).ToDateTime(TimeOnly.MinValue);

    private static DateTime InicioDelDiaUtc(DateTime diaRd) =>
        DiaRd.InicioUtc(DateOnly.FromDateTime(diaRd));

    // --- CSV ---

    /// <summary>
    /// Una celda de texto: entre comillas si lleva coma, comillas o salto de línea, y con un
    /// apóstrofo delante si empieza como una fórmula (=, +, -, @), para que Excel no la ejecute.
    /// </summary>
    private static string Texto(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        if (valor[0] is '=' or '+' or '-' or '@' or '\t' or '\r') valor = "'" + valor;
        return valor.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;
    }
}
