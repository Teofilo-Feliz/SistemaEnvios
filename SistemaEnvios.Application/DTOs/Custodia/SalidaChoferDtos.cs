namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Transportación entrega varios envíos juntos al mismo chofer, con un solo QR. Cada envío se
/// confirma o rechaza por separado; lo único que comparten es el QR de la salida.
/// </summary>
public sealed class EntregarSalidaRequest
{
    public IReadOnlyList<int> EnvioIds { get; init; } = [];
    public int ChoferInternoId { get; init; }
}

/// <summary>Lo que ve Transportación mientras muestra el QR de la salida.</summary>
public sealed record SalidaChoferResponse(
    Guid TokenSalida,
    int ChoferInternoId,
    string NombreChofer,
    bool ChoferVinculado,
    IReadOnlyList<EntregaSalidaItem> Entregas);

/// <summary>Una entrega de la salida, con el destino para que se distinga de las demás.</summary>
public sealed record EntregaSalidaItem(EntregaChoferEstadoResponse Entrega, string Destino);

/// <summary>Lo que ve el chofer al escanear el QR de una salida: cada envío con su propio token.</summary>
public sealed record SalidaParaChoferResponse(
    Guid TokenSalida,
    IReadOnlyList<EntregaParaChoferResponse> Entregas);
