namespace SistemaEnvios.Application.DTOs.Dashboard;

public sealed record DashboardResponse(
    DashboardSummary Summary,
    IReadOnlyCollection<DashboardPeriodPoint> Evolution,
    IReadOnlyCollection<DashboardStatusPoint> StatusByMonth,
    IReadOnlyCollection<DashboardLabelValue> ShipmentsByOrigin,
    IReadOnlyCollection<DashboardLabelValue> EquipmentByType,
    IReadOnlyCollection<DashboardIndicador> Indicadores,
    IReadOnlyCollection<DashboardUltimoEnvio> Ultimos);

public sealed record DashboardSummary(int TotalEnvios, int EnTransito, int Incidencias, int PendientesRecepcion, int Recibidos, int EnRevision, int Cerrados);
public sealed record DashboardPeriodPoint(string Month, int Total, int EnTransito, int Recibidos, int Cerrados);
public sealed record DashboardStatusPoint(string Month, string Estado, int Total);
public sealed record DashboardLabelValue(string Label, int Total);

/// <summary>Los envíos más recientes del mismo conjunto que cuenta el tablero (pestaña y módulo).</summary>
public sealed record DashboardUltimoEnvio(int EnvioId, string NumeroEnvio, string EstadoCodigo, DateTime FechaCreacion);

/// <summary>
/// Un mosaico del tablero. Cambian según el módulo elegido (Equipos cuenta equipos, no envíos).
/// <paramref name="Estados"/> son los códigos de etapa que suma: la pantalla abre la lista de
/// Envíos filtrada por ellos al pulsarlo. Vacío: abre la lista sin filtro de etapa.
/// </summary>
public sealed record DashboardIndicador(string Clave, string Titulo, int Valor, IReadOnlyCollection<string> Estados);
