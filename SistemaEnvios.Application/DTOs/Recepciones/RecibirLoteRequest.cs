namespace SistemaEnvios.Application.DTOs.Recepciones;

/// <summary>
/// Recibir varios envíos de una vez, todos sus equipos conformes. Es para el caso de rutina —el
/// lote que llegó bien—; un envío con algo que contar se recibe en su pantalla, equipo por equipo.
/// </summary>
public sealed class RecibirLoteRequest
{
    public const int MaximoEnvios = 100;

    public IReadOnlyList<int> EnvioIds { get; init; } = [];
}

/// <summary>Un envío que el lote no recibió, con el motivo para poder atenderlo a mano.</summary>
public sealed record EnvioOmitidoLoteResponse(int EnvioId, string? NumeroEnvio, string Motivo);

public sealed record RecepcionLoteResponse(
    IReadOnlyList<int> Recibidos,
    IReadOnlyList<EnvioOmitidoLoteResponse> Omitidos);
