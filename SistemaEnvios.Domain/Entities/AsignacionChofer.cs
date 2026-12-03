using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Una entrega del envío a un chofer: un tramo de custodia. Hay una por cada vez que el envío
/// cambia de chofer (la entrega inicial y cada transbordo), así que el historial de quién lo tuvo
/// y cuándo vive aquí.
/// </summary>
/// <remarks>
/// La base admite una sola asignación activa por envío. Mientras está Pendiente, responde quien
/// entregó; al confirmar, responde el chofer. Rechazo o vencimiento devuelven el envío a
/// <see cref="EstadoOrigenId"/>, que es la única regla para los tres orígenes posibles (filial,
/// Transportación o un transbordo).
/// </remarks>
public sealed class AsignacionChofer
{
    public int AsignacionChoferId { get; set; }
    public int EnvioId { get; set; }
    public int TransporteId { get; set; }
    public int ChoferInternoId { get; set; }

    /// <summary>Estado al que vuelve el envío si el chofer rechaza o el QR vence.</summary>
    public int EstadoOrigenId { get; set; }

    public Guid EntregadoPorUsuarioId { get; set; }

    /// <summary>Solo en un transbordo: el chofer A que le entrega al chofer B.</summary>
    public int? EntregadoPorChoferInternoId { get; set; }

    /// <summary>Lo que va en el QR. Aleatorio: no revela ni permite adivinar el envío.</summary>
    public Guid TokenQr { get; set; }

    /// <summary>
    /// Solo si el envío se entregó junto con otros al mismo chofer: el token del QR de esa salida,
    /// compartido por todas sus asignaciones. Cada una sigue con su propio <see cref="TokenQr"/>.
    /// </summary>
    public Guid? TokenSalida { get; set; }

    /// <summary>
    /// Solo mientras el chofer espera que Transportación confirme lo que entregó en la sede: el
    /// token del QR que muestra su teléfono. Uno por lote, compartido por todas las asignaciones
    /// que entregó juntas.
    /// </summary>
    public Guid? TokenEntregaSede { get; set; }

    /// <summary>
    /// El código corto de ese mismo lote (6 caracteres sin 0/O/1/I/L), para escribirlo si la
    /// cámara no lee el QR.
    /// </summary>
    public string? CodigoEntregaSede { get; set; }

    /// <summary>
    /// Desde cuándo valen ese token y ese código. Al renovarlos cambia solo esta fecha;
    /// <see cref="FechaEntregaDestino"/> sigue diciendo cuándo el chofer lo dejó de verdad.
    /// </summary>
    public DateTime? FechaCodigoEntregaSede { get; set; }

    /// <summary>
    /// Hasta cuándo valen ese token y ese código: se fija al generarlos o renovarlos con
    /// MIN_VENCIMIENTO_CODIGO_SEDE, y un cambio posterior del parámetro no lo mueve. Null en las
    /// filas de antes de esta columna: se cuenta desde <see cref="FechaCodigoEntregaSede"/>.
    /// </summary>
    public DateTime? VenceCodigoEntregaSede { get; set; }

    /// <summary>
    /// Quién tomó el QR (o el código) de este lote en la sede: el primero con permiso de confirmar
    /// que lo escaneó o lo escribió. Desde ese momento solo esa persona puede confirmarlo y el QR
    /// desaparece del teléfono del chofer. Se escribe y se borra en todas las asignaciones del lote
    /// a la vez; se borra al confirmar, al renovar el código con liberar y cuando el
    /// superadministrador lo libera. Null mientras nadie lo ha tomado.
    /// </summary>
    public Guid? EscaneoSedePorUsuarioId { get; set; }

    /// <summary>
    /// El nombre de quien tomó el lote, al momento de tomarlo: es lo que leen el chofer y quien
    /// intente escanearlo después ("Ya lo está recibiendo …"). Se borra junto con la toma.
    /// </summary>
    public string? NombreEscaneoSede { get; set; }

    /// <summary>Cuándo se tomó el lote (hora del servidor). Se borra junto con la toma.</summary>
    public DateTime? FechaEscaneoSede { get; set; }

    /// <summary>
    /// Hasta cuándo vale el QR de la entrega (<see cref="TokenQr"/>) si nadie lo escanea: se fija al
    /// crear la asignación con MIN_VENCIMIENTO_QR_CHOFER, y un cambio posterior del parámetro no lo
    /// mueve. Null en las filas de antes de esta columna: se cuenta desde <see cref="FechaEntrega"/>.
    /// </summary>
    public DateTime? VenceQr { get; set; }

    public DateTime FechaEntrega { get; set; }
    public DateTime? FechaPrimerEscaneo { get; set; }
    public DateTime? FechaConfirmacion { get; set; }
    public DateTime? FechaEntregaDestino { get; set; }
    public DateTime? FechaFin { get; set; }
    public ResultadoAsignacionChoferEnum Resultado { get; set; }
    public TipoConfirmacionChoferEnum? TipoConfirmacion { get; set; }

    /// <summary>Motivo del rechazo, de la confirmación manual, del retiro declarado o del transbordo.</summary>
    public string? Motivo { get; set; }

    public int? IncidenciaId { get; set; }

    /// <summary>Marcan que la alerta ya salió, para no repetirla en cada revisión.</summary>
    public DateTime? FechaAlertaEscaneo { get; set; }
    public DateTime? FechaAlertaRecepcion { get; set; }

    /// <summary>
    /// El vehículo con que salió el chofer en este tramo: el de su plan de hoy (día de RD) sin
    /// terminar, al crear la asignación. Null si no tenía plan, o en las filas de antes de esta
    /// columna. Se sella al nacer y nunca cambia, aunque después cambie el plan.
    /// </summary>
    public int? VehiculoId { get; set; }

    /// <summary>La placa del vehículo en ese momento: un cambio posterior de la placa no la mueve.</summary>
    public string? PlacaVehiculoAlMomento { get; set; }

    public bool Activa { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Envio Envio { get; set; } = null!;
    public Transporte Transporte { get; set; } = null!;
    public ChoferInterno ChoferInterno { get; set; } = null!;
    public EstadoEnvio EstadoOrigen { get; set; } = null!;
    public ChoferInterno? EntregadoPorChofer { get; set; }
    public Incidencia? Incidencia { get; set; }
    public Vehiculo? Vehiculo { get; set; }
    public ICollection<EventoCustodia> Eventos { get; set; } = [];
}
