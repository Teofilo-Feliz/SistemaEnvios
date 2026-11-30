using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Equipos;

public sealed record EquipoResponse(
    int EquipoId,
    string? CodigoActivo,
    string? NumeroSerie,
    int TipoEquipoId,
    int UbicacionActualId,
    string Marca,
    string Modelo,
    string? Observaciones,
    // Salió de su filial y no ha vuelto (caso abierto). Solo lo llena el listado.
    bool FueraDeFilial = false,
    // Va en un envío que ya salió (el chofer confirmó). Su ubicación sigue siendo el origen hasta que
    // lo reciban, así que sin esto la pantalla decía "Azua" de un equipo que va en la carretera.
    bool EnCamino = false,
    // Desde que sale hasta que lo reciben: hacia dónde va, con quién y en qué envío. Para decir
    // dónde está exactamente en vez de la ubicación guardada, que no cambia hasta la recepción.
    string? DestinoEnCamino = null,
    string? ResponsableEnCamino = null,
    string? EnvioEnCamino = null,
    // En la base de Transportación, de paso hacia su destino.
    bool EnTransportacion = false,
    // Ya llegó al destino (está ahí), pero la recepción no se ha completado.
    bool PendienteDeRecibir = false,
    // La filial dueña del equipo (null: sin filial).
    int? UbicacionAsignadaId = null,
    string? UbicacionAsignadaNombre = null,
    EstadoInventarioEquipoEnum EstadoInventario = EstadoInventarioEquipoEnum.Activo,
    bool ValidadoEnGlpi = false);
