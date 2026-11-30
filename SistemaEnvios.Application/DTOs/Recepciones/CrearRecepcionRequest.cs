namespace SistemaEnvios.Application.DTOs.Recepciones;

public sealed class CrearRecepcionRequest
{
    public int EnvioId { get; init; }
    public Guid? TecnicoAsignadoUsuarioId { get; init; }
    public string? Observaciones { get; init; }

    /// <summary>
    /// Por qué Tecnología recibe directo desde Transportación sin que Trámite y Archivo lo haya
    /// recogido (respaldo). Obligatorio solo en ese caso: envío institucional hacia Tecnología en
    /// RECIBIDO_TRANSPORTACION. En los demás se ignora.
    /// </summary>
    public string? MotivoSinTramite { get; init; }
}
