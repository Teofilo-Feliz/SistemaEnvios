namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un traslado de Trámite y Archivo: quién recogió el envío en Transportación y cuándo lo entregó
/// en Tecnología. Hay uno por cada recogida.
/// </summary>
/// <remarks>
/// Se abre al recoger (RECIBIDO_TRAMITE_ARCHIVO) y se cierra al entregar en Tecnología
/// (<see cref="FechaEntrega"/>) o cuando Tecnología recibe directo. La base admite un solo traslado
/// activo por envío. Si un compañero entrega en nombre de quien recogió, queda su usuario en
/// <see cref="EntregadoPorUsuarioId"/> y el motivo en <see cref="MotivoEntregaEnNombre"/>.
/// </remarks>
public sealed class TrasladoTramite
{
    public int TrasladoTramiteId { get; set; }
    public int EnvioId { get; set; }

    /// <summary>Quien recogió en Transportación (usuario de AuthManager).</summary>
    public Guid UsuarioId { get; set; }

    /// <summary>Su nombre al momento de recoger.</summary>
    public string NombreUsuario { get; set; } = null!;

    public DateTime FechaRecogida { get; set; }
    public DateTime? FechaEntrega { get; set; }

    /// <summary>Solo cuando entregó otro de Trámite en nombre de quien recogió.</summary>
    public Guid? EntregadoPorUsuarioId { get; set; }

    public string? MotivoEntregaEnNombre { get; set; }

    /// <summary>
    /// Solo mientras Trámite espera que Tecnología confirme lo que entregó: el token del QR que
    /// muestra su teléfono. Uno por lote, compartido por todos los traslados que entregó juntos.
    /// </summary>
    public Guid? TokenEntrega { get; set; }

    /// <summary>
    /// El código corto de ese mismo lote (6 caracteres sin 0/O/1/I/L), para escribirlo si la
    /// cámara no lee el QR.
    /// </summary>
    public string? CodigoEntrega { get; set; }

    /// <summary>
    /// Desde cuándo valen ese token y ese código. Al renovarlos cambia solo esta fecha;
    /// <see cref="FechaEntrega"/> sigue diciendo cuándo Trámite lo dejó de verdad.
    /// </summary>
    public DateTime? FechaCodigoEntrega { get; set; }

    /// <summary>
    /// Hasta cuándo valen ese token y ese código: se fija al generarlos o renovarlos con
    /// MIN_VENCIMIENTO_CODIGO_TECNOLOGIA, y un cambio posterior del parámetro no lo mueve. Null en
    /// las filas de antes de esta columna: se cuenta desde <see cref="FechaCodigoEntrega"/>.
    /// </summary>
    public DateTime? VenceCodigoEntrega { get; set; }

    /// <summary>
    /// Quién tomó el QR (o el código) de este lote en Tecnología: el primero con permiso de
    /// confirmar que lo escaneó o lo escribió. Desde ese momento solo esa persona puede confirmarlo
    /// y el QR desaparece del teléfono de Trámite. Se escribe y se borra en todos los traslados del
    /// lote a la vez; se borra al confirmar y al renovar el código con liberar. Null mientras nadie
    /// lo ha tomado.
    /// </summary>
    public Guid? EscaneoEntregaPorUsuarioId { get; set; }

    /// <summary>
    /// El nombre de quien tomó el lote, al momento de tomarlo: es lo que leen Trámite y quien
    /// intente escanearlo después ("Ya lo está recibiendo …"). Se borra junto con la toma.
    /// </summary>
    public string? NombreEscaneoEntrega { get; set; }

    /// <summary>Cuándo se tomó el lote (hora del servidor). Se borra junto con la toma.</summary>
    public DateTime? FechaEscaneoEntrega { get; set; }

    public bool Activo { get; set; }

    /// <summary>
    /// Para que dos tomas del mismo lote a la vez no se pisen: la que llega segunda choca, recarga
    /// y ve quién lo tomó (20261204_QrDeUnSoloUso.sql).
    /// </summary>
    public byte[] RowVersion { get; set; } = [];

    public Envio Envio { get; set; } = null!;
}
