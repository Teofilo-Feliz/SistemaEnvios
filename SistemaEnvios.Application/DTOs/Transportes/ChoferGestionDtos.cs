using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Transportes;

/// <summary>Estado del vínculo chofer–usuario que muestra la tarjeta. Se calcula al listar; no se guarda.</summary>
public enum EstadoVinculoChofer
{
    Vinculado = 1,
    Esperando = 2,
    Conflicto = 3,
    Inactivo = 4
}

/// <summary>Filtro del listado de gestión de choferes. Los conteos ignoran <see cref="Estado"/>.</summary>
public sealed class ConsultarGestionChoferesRequest : ParametrosPagina
{
    public string? Search { get; init; }
    public EstadoVinculoChofer? Estado { get; init; }
}

/// <param name="MotivoConflicto">Qué está mal y cómo se arregla; solo en <see cref="EstadoVinculoChofer.Conflicto"/>.</param>
/// <param name="NombreUsuario">Usuario vinculado (no el encontrado por código).</param>
public sealed record ChoferGestionResponse(
    int ChoferInternoId, string NombreCompleto, string NumeroEmpleado, bool Activo,
    EstadoVinculoChofer Estado, string? MotivoConflicto, string? NombreUsuario, string? CorreoUsuario, string? PosicionUsuario);

public sealed record ConteoEstadosChoferResponse(int Todos, int Vinculados, int Esperando, int Conflicto, int Inactivos);

public sealed record GestionChoferesResponse(PaginaResponse<ChoferGestionResponse> Pagina, ConteoEstadosChoferResponse Conteos);
