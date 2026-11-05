using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Pantalla "Mis envíos" del chofer.</summary>
/// <param name="Vinculado">False si su usuario aún no está vinculado a un chofer: no ve nada.</param>
/// <param name="PorConfirmar">Entregas que le hicieron y todavía no confirma.</param>
/// <param name="Grupos">Lo que tiene a su cargo, agrupado por dónde lo va a entregar.</param>
/// <remarks>Solo lo vigente. Lo que ya terminó está en el historial del chofer.</remarks>
public sealed record MisEnviosResponse(
    bool Vinculado,
    IReadOnlyList<EntregaPendienteChofer> PorConfirmar,
    IReadOnlyList<GrupoDestinoChofer> Grupos);

/// <summary>
/// Una entrega que ya terminó para el chofer: la entregó en destino, la rechazó, pasó a otro
/// chofer o venció. Es lo que muestra su historial.
/// </summary>
public sealed record EntregaCerradaChofer(
    int EnvioId, string NumeroEnvio, string Origen, string Destino,
    ResultadoAsignacionChoferEnum Resultado, DateTime Fecha, string? Motivo);

public sealed record EntregaPendienteChofer(
    Guid TokenQr, int EnvioId, string NumeroEnvio, string Origen, int CantidadEquipos,
    DateTime FechaEntrega, DateTime? FechaPrimerEscaneo);

/// <param name="Clave">"TRANSPORTACION" para todo lo que va hacia Tecnología; "UBICACION-{id}" por filial.</param>
/// <param name="PermiteLote">Solo en Transportación: ahí todo llega al mismo sitio.</param>
public sealed record GrupoDestinoChofer(
    string Clave, string Destino, bool PermiteLote, IReadOnlyList<EnvioChoferItem> Envios);

public sealed record EnvioChoferItem(
    int EnvioId, string NumeroEnvio, string Origen, string Destino, int CantidadEquipos, string EstadoCodigo);

/// <summary>Lo que ve el chofer al escanear el QR.</summary>
public sealed record EntregaParaChoferResponse(
    Guid TokenQr, int EnvioId, string NumeroEnvio, string Origen, string Destino,
    ResultadoAsignacionChoferEnum Resultado, IReadOnlyList<EquipoParaVerificar> Equipos);

public sealed record EquipoParaVerificar(
    int EnvioEquipoId, string? CodigoActivo, string? NumeroSerie, string TipoEquipo, string Marca, string Modelo);

public sealed class ConfirmarEntregaRequest
{
    /// <summary>Los equipos que el chofer marcó; tienen que ser exactamente los del envío.</summary>
    public IReadOnlyList<int> EnvioEquipoIds { get; init; } = [];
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
