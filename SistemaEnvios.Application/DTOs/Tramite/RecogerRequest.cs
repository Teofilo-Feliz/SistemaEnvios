using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Los envíos que Trámite y Archivo recoge juntos en Transportación.</summary>
public sealed class RecogerRequest
{
    public IReadOnlyList<RecogerEnvioRequest> Envios { get; init; } = [];
    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <summary>Un envío del lote: tiene que traer todos sus equipos, cada uno una sola vez.</summary>
public sealed class RecogerEnvioRequest
{
    public int EnvioId { get; init; }
    public IReadOnlyList<EquipoRecogidoRequest> Equipos { get; init; } = [];
}

/// <summary>Lo que se encontró de un equipo. Falta y Dañado exigen comentario.</summary>
public sealed class EquipoRecogidoRequest
{
    public int EnvioEquipoId { get; init; }
    public ResultadoRecogidaEquipoEnum Resultado { get; init; }
    public string? Comentario { get; init; }
}
