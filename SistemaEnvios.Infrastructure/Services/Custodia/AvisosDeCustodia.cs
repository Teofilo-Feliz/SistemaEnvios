using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Los avisos que produce la custodia, en un solo sitio: la llegada a Transportación la registra
/// tanto el chofer (por lote) como el encargado (respaldo), y Tecnología debe recibir lo mismo.
/// </summary>
public static class AvisosDeCustodia
{
    public const string TipoDisponibleParaTecnologia = "ENVIO_DISPONIBLE_TECNOLOGIA";

    public static Notificacion DisponibleParaTecnologia(Envio envio, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoDisponibleParaTecnologia,
        Titulo = "Envío disponible para retiro",
        Mensaje = $"El envío {envio.NumeroEnvio} fue recibido y está disponible para ser retirado de Transportación.",
        DestinatarioRol = "TECNOLOGIA",
        FechaCreacion = fecha
    };
}
