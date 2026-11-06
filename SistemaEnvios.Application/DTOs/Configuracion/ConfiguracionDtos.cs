using SistemaEnvios.Application.DTOs.Common;

namespace SistemaEnvios.Application.DTOs.Configuracion;

/// <summary>
/// Estado de la validación de tickets con GLPI. Lo lee cualquier usuario autenticado: quien crea
/// o edita envíos ve el aviso "apagada desde {Desde} por {CambiadoPor}".
/// </summary>
/// <param name="Tiempos">Esperas y frecuencias de la integración, editables desde esta sección.</param>
public sealed record EstadoGlpiResponse(
    bool Activa, DateTime? Desde, string? CambiadoPor, int TicketsSinValidar,
    IReadOnlyList<SistemaEnvios.Application.DTOs.Custodia.ParametroSistemaResponse>? Tiempos = null);

public sealed class CorregirTicketRequest
{
    public string NumeroTicket { get; init; } = "";
}

public sealed class CambiarInterruptorRequest
{
    public bool Activo { get; init; }
}

/// <param name="EnviosEnCurso">Envíos con transporte privado que aún no terminan: apagarlo no los detiene.</param>
public sealed record EstadoTransportePrivadoResponse(
    bool Existe, bool Activo, string? Nombre, int EnviosEnCurso, DateTime? FechaModificacion, string? ModificadoPor);

public sealed record TicketSinValidarResponse(
    int EnvioEquipoId,
    int EnvioId,
    string NumeroEnvio,
    string NumeroTicket,
    string? NumeroSerie,
    string? Marca,
    string? Modelo,
    string EstadoEnvio,
    DateTime FechaCreacion,
    string? MotivoRechazo);

/// <summary>Resultado de revalidar un ticket contra GLPI.</summary>
public sealed record RevalidacionTicketResponse(int EnvioEquipoId, string NumeroTicket, bool Validado, string? Motivo);

public sealed record CambioConfiguracionResponse(
    string Seccion,
    string Elemento,
    string? ValorAnterior,
    string? ValorNuevo,
    DateTime Fecha,
    string? Usuario);

public sealed class ConsultarHistorialConfiguracionRequest : ParametrosPagina
{
    /// <summary>Ver <c>SeccionesConfiguracion</c>. Vacío: todas.</summary>
    public string? Seccion { get; init; }
}

public sealed record TipoIncidenciaResponse(string Codigo, string Nombre, string Ambito, bool Activo, bool Sistema);

public sealed class ConsultarTiposIncidenciaRequest
{
    /// <summary>TRAMO o EQUIPO. Vacío: todos.</summary>
    public string? Ambito { get; init; }

    public bool SoloActivos { get; init; } = true;
}

public sealed class CrearTipoIncidenciaRequest
{
    public string Codigo { get; init; } = "";
    public string Nombre { get; init; } = "";
    public string Ambito { get; init; } = "";
}

public sealed class ActualizarTipoIncidenciaRequest
{
    public string Nombre { get; init; } = "";
}
