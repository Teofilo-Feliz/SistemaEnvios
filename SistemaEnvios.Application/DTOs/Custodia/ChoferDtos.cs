using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Pantalla "Mis envíos" del chofer.</summary>
/// <param name="Vinculado">False si su usuario aún no está vinculado a un chofer: no ve nada.</param>
/// <param name="PorConfirmar">Entregas que le hicieron y todavía no confirma.</param>
/// <param name="Grupos">Lo que tiene a su cargo, agrupado por dónde lo va a entregar.</param>
/// <param name="CustodiaDeclaradaPorReconocer">
/// Envíos que quien entregó declaró que se llevó sin confirmar: el chofer debe reconocerlos o
/// reportar un faltante.
/// </param>
/// <param name="EsperandoOtroChofer">
/// Envíos que Transportación le pasó a otro chofer y ese chofer aún no confirma: mientras tanto
/// sigue respondiendo por ellos.
/// </param>
/// <remarks>Solo lo vigente. Lo que ya terminó está en el historial del chofer.</remarks>
public sealed record MisEnviosResponse(
    bool Vinculado,
    IReadOnlyList<EntregaPendienteChofer> PorConfirmar,
    IReadOnlyList<GrupoDestinoChofer> Grupos,
    IReadOnlyList<int> CustodiaDeclaradaPorReconocer,
    IReadOnlyList<EnvioEsperandoChofer> EsperandoOtroChofer);

/// <summary>Un envío del chofer que espera a que el chofer nuevo lo confirme.</summary>
public sealed record EnvioEsperandoChofer(int EnvioId, string NumeroEnvio, string Destino, string ChoferNuevo, DateTime Desde);

/// <summary>
/// Una entrega que ya terminó para el chofer: la entregó en destino, la rechazó, pasó a otro
/// chofer o venció. Es lo que muestra su historial.
/// </summary>
/// <param name="Chofer">Quién la llevaba: lo que distingue las filas cuando Global ve el historial de todos.</param>
/// <param name="PlacaVehiculo">La placa sellada en el tramo; null si salió sin plan.</param>
/// <param name="Vehiculo">"Marca Modelo" del vehículo del tramo; null si salió sin plan.</param>
public sealed record EntregaCerradaChofer(
    int EnvioId, string NumeroEnvio, string Origen, string Destino,
    ResultadoAsignacionChoferEnum Resultado, DateTime Fecha, string? Motivo, string Chofer = "",
    string? PlacaVehiculo = null, string? Vehiculo = null);

/// <summary>Un chofer para el filtro del historial que consulta Global.</summary>
public sealed record ChoferDelHistorial(int ChoferInternoId, string Nombre, bool Activo);

public sealed record EntregaPendienteChofer(
    Guid TokenQr, int EnvioId, string NumeroEnvio, string Origen, int CantidadEquipos,
    DateTime FechaEntrega, DateTime? FechaPrimerEscaneo);

/// <param name="Clave">"TRANSPORTACION" para todo lo que va hacia Tecnología; "UBICACION-{id}" por filial.</param>
/// <param name="PermiteLote">Si se entregan varios de un toque: siempre (cada grupo es un solo destino, y en la filial va un QR por lote).</param>
public sealed record GrupoDestinoChofer(
    string Clave, string Destino, bool PermiteLote, IReadOnlyList<EnvioChoferItem> Envios);

/// <param name="TokenEntregaSede">
/// Solo si el chofer ya lo entregó en la sede y Transportación aún no confirma
/// (PENDIENTE_RECEPCION_TRANSPORTACION): el token del QR que muestra su teléfono.
/// </param>
/// <param name="CodigoEntregaSede">
/// El código corto de ese mismo lote, en el mismo caso. Null si alguien de Transportación ya lo
/// tomó (QR de un solo uso): el token se conserva, pero el QR ya no se muestra.
/// </param>
/// <param name="VenceEntregaSede">Cuándo vence ese QR, en el mismo caso.</param>
/// <param name="EscaneadoSedePor">Quién de Transportación tomó el lote; null mientras nadie lo ha tomado.</param>
/// <param name="FechaEscaneoSede">Cuándo lo tomó; null mientras nadie lo ha tomado.</param>
public sealed record EnvioChoferItem(
    int EnvioId, string NumeroEnvio, string Origen, string Destino, int CantidadEquipos, string EstadoCodigo,
    Guid? TokenEntregaSede = null, string? CodigoEntregaSede = null, DateTime? VenceEntregaSede = null,
    string? EscaneadoSedePor = null, DateTime? FechaEscaneoSede = null);

/// <summary>Lo que ve el chofer al escanear el QR.</summary>
/// <param name="ChoferAnterior">
/// En un cambio de chofer en ruta, quién traía el envío. Solo ahí puede marcar equipos que faltan.
/// </param>
public sealed record EntregaParaChoferResponse(
    Guid TokenQr, int EnvioId, string NumeroEnvio, string Origen, string Destino,
    ResultadoAsignacionChoferEnum Resultado, IReadOnlyList<EquipoParaVerificar> Equipos,
    string? ChoferAnterior = null);

public sealed record EquipoParaVerificar(
    int EnvioEquipoId, string? CodigoActivo, string? NumeroSerie, string TipoEquipo, string Marca, string Modelo);

public sealed class ConfirmarEntregaRequest
{
    /// <summary>Los equipos que el chofer marcó; junto con los faltantes, tienen que ser exactamente los del envío.</summary>
    public IReadOnlyList<int> EnvioEquipoIds { get; init; } = [];

    /// <summary>
    /// Solo en un cambio de chofer: los equipos que no le llegaron. Cada uno queda como incidencia
    /// FALTANTE atribuida al chofer anterior.
    /// </summary>
    public IReadOnlyList<int> EnvioEquipoIdsFaltantes { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <summary>Los envíos que el chofer entrega juntos en Transportación (la sede).</summary>
public sealed class EntregaLoteRequest
{
    public IReadOnlyList<int> EnvioIds { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

public sealed record EntregaLoteResponse(int Entregados, IReadOnlyList<string> NumerosEnvio);

/// <summary>
/// Lo que el chofer declaró entregado en la sede y que Transportación todavía tiene que confirmar.
/// El teléfono muestra el QR del <paramref name="Token"/> y el <paramref name="Codigo"/> corto.
/// </summary>
/// <param name="Token">El mismo para todo el lote; va en el QR.</param>
/// <param name="Codigo">6 caracteres sin 0/O/1/I/L, para escribirlo si la cámara no lee el QR.</param>
/// <param name="VenceEn">Hasta cuándo sirve el QR (el que guardó al generarse, con MIN_VENCIMIENTO_CODIGO_SEDE); después el chofer puede renovarlo.</param>
public sealed record EntregaSedeResponse(
    int Entregados, IReadOnlyList<string> NumerosEnvio, Guid Token, string Codigo, DateTime VenceEn);

/// <summary>Ubicación opcional del chofer al entregar en una filial.</summary>
public sealed class UbicacionChoferRequest
{
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

public sealed class RechazarEntregaRequest
{
    public string Motivo { get; init; } = string.Empty;
    public IReadOnlyList<int> EnvioEquipoIdsFaltantes { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}
