namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>
/// Lo que se guarda de un chofer en el plan de un día. Sin vehículo y sin ruta: no sale ese día.
/// Con ruta hace falta el vehículo.
/// </summary>
public sealed class GuardarPlanChoferRequest
{
    public int? VehiculoId { get; init; }
    public IReadOnlyList<int> UbicacionIds { get; init; } = [];
}

/// <summary>Una filial de la ruta del día.</summary>
public sealed record ParadaRutaResponse(int UbicacionId, string Nombre, bool EsEmergencia);

/// <summary>
/// Un chofer en el plan del día. <paramref name="Vehiculo"/> es "Marca Modelo"; las paradas van por
/// nombre de filial.
/// </summary>
public sealed record FilaPlanDiaResponse(
    int ChoferInternoId, string NombreChofer, string NumeroEmpleado, bool ChoferActivo,
    int? VehiculoId, string? Placa, string? Vehiculo, IReadOnlyList<ParadaRutaResponse> Ruta,
    bool TerminoRuta, DateTime? FechaTerminoRuta, bool EsEmergencia);

/// <summary>
/// El plan de un día de RD: los choferes activos más los que tienen fila ese día, por nombre.
/// <paramref name="Editable"/>: hoy y días futuros; los pasados solo se consultan.
/// <paramref name="SolicitudesAbiertas"/>: los viajes de emergencia de ese día que nadie ha atendido.
/// </summary>
public sealed record PlanDiaResponse(DateOnly Fecha, DateOnly Hoy, bool Editable, IReadOnlyList<FilaPlanDiaResponse> Filas,
    IReadOnlyList<SolicitudViajeEmergenciaResponse>? SolicitudesAbiertas = null);

/// <summary>La filial pide un viaje de emergencia para hoy (RD). Motivo corto obligatorio.</summary>
public sealed class SolicitarViajeEmergenciaRequest
{
    public int UbicacionId { get; init; }
    public string? Motivo { get; init; }
}

/// <summary>
/// Un viaje de emergencia pedido por una filial. <paramref name="YaExistia"/>: ya había una abierta
/// hoy para esa filial y se devuelve esa (sin aviso nuevo).
/// </summary>
public sealed record SolicitudViajeEmergenciaResponse(int SolicitudViajeEmergenciaId, DateOnly Fecha, int UbicacionId, string Filial,
    string Motivo, DateTime FechaSolicitud, bool Atendida, bool YaExistia);

/// <summary>
/// Resultado de copiar el plan del día anterior: filas creadas y filas de origen omitidas (el chofer
/// ya tenía plan, chofer o vehículo inactivo, o el vehículo ya está con otro chofer ese día).
/// </summary>
public sealed record CopiaPlanResponse(int Copiados, int Omitidos);

/// <summary>Reabrir la fila de un chofer que terminó su ruta hoy. Sin vehículo: el mismo que llevaba.</summary>
public sealed class ReabrirRutaRequest
{
    public int? VehiculoId { get; init; }
}

/// <summary>Un chofer que sale hoy con vehículo y no ha terminado su ruta. <paramref name="Vehiculo"/> es "Marca Modelo".</summary>
public sealed record ChoferPlanHoyResponse(int ChoferInternoId, string Placa, string Vehiculo);

/// <summary>
/// Los choferes que la filial puede elegir hoy. <paramref name="Requerido"/>: PLAN_DIARIO_REQUERIDO
/// encendido; entonces son los de la ruta de hoy de esa filial, y si no, todos los activos.
/// <paramref name="SolicitudAbierta"/>: el viaje de emergencia de hoy de esa filial, si sigue sin atender.
/// </summary>
public sealed record ChoferesDeRutaResponse(bool Requerido, IReadOnlyList<ChoferInternoResponse> Choferes,
    SolicitudViajeEmergenciaResponse? SolicitudAbierta = null);
