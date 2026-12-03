using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>Alta o edición de un vehículo. Todo es obligatorio; los nulos los rechaza el servicio con un mensaje claro.</summary>
public sealed class GuardarVehiculoRequest
{
    public int VehiculoId { get; init; }
    public string? Placa { get; init; }
    public string? Marca { get; init; }
    public string? Modelo { get; init; }
    public string? Color { get; init; }
    public TipoVehiculoEnum? Tipo { get; init; }
}

/// <summary>Filtro del catálogo de vehículos. Los conteos ignoran <see cref="Activo"/>.</summary>
public sealed class ConsultarVehiculosRequest : ParametrosPagina
{
    public string? Search { get; init; }
    public bool? Activo { get; init; }
}

public sealed record VehiculoResponse(int VehiculoId, string Placa, string Marca, string Modelo, string Color, TipoVehiculoEnum Tipo, bool Activo);

public sealed record ConteoVehiculosResponse(int Todos, int Activos, int Inactivos);

public sealed record VehiculosResponse(PaginaResponse<VehiculoResponse> Pagina, ConteoVehiculosResponse Conteos);
