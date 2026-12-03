using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Filtros del monitor de custodia. Las fechas son días calendario en hora de República
/// Dominicana: Desde y Hasta se incluyen completos.
/// </summary>
public sealed class ConsultarEventosCustodiaRequest : ParametrosPagina
{
    public DateTime? Desde { get; init; }
    public DateTime? Hasta { get; init; }

    /// <summary>Filial de origen o de destino del envío.</summary>
    public int? UbicacionId { get; init; }

    public int? ChoferInternoId { get; init; }
    public string? Tipo { get; init; }
    public string? NumeroEnvio { get; init; }
}

/// <summary>Una fila del monitor. <c>Titulo</c> es el tipo en palabras; <c>Usuario</c>, "Sistema" si lo generó el sistema.</summary>
public sealed record EventoCustodiaResponse(
    long EventoCustodiaId,
    DateTime Fecha,
    int EnvioId,
    string NumeroEnvio,
    string Tipo,
    string Titulo,
    string? NombreChofer,
    string Usuario,
    string Origen,
    string Destino,
    decimal? Latitud,
    decimal? Longitud,
    string? Observaciones);

public sealed record ChoferConEnvios(int ChoferInternoId, string NombreCompleto, int Envios, DateTime? UltimoEvento);

public sealed record IndicadoresCustodiaResponse(
    int EscaneadosSinConfirmar,
    int IntentosNoAutorizadosHoy,
    int RetirosDeclaradosHoy,
    int AlertasAbiertas,
    IReadOnlyList<ChoferConEnvios> Choferes);

/// <summary>Un paso en la vida del envío: un cambio de estado (<c>ESTADO</c>) o un evento de custodia (<c>EVENTO</c>).</summary>
public sealed record LineaDeTiempoItem(
    DateTime Fecha,
    string Clase,
    string Codigo,
    string Titulo,
    string Usuario,
    string? Observaciones,
    // Solo en los eventos de custodia: lo mismo que el monitor muestra de cada uno.
    string? NombreChofer = null,
    decimal? Latitud = null,
    decimal? Longitud = null,
    // Solo en los eventos de un tramo: el vehículo con que salió el chofer, sellado al crearlo.
    string? PlacaVehiculo = null,
    string? Vehiculo = null);

/// <summary>El CSV exportado y su nombre (<c>custodia_{desde}_{hasta}.csv</c>, con el rango ya resuelto).</summary>
public sealed record ArchivoCsv(string Nombre, byte[] Contenido);
