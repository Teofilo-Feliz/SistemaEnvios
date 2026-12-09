using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Los avisos que produce la custodia, en un solo sitio: la llegada a Transportación la registra
/// tanto el chofer (por lote) como el encargado (respaldo), y Trámite y Archivo debe recibir lo mismo.
/// </summary>
public static class AvisosDeCustodia
{
    public const string TipoDisponibleParaTecnologia = "ENVIO_DISPONIBLE_TECNOLOGIA";

    /// <summary>El chofer escaneó el QR y no confirma.</summary>
    public const string TipoEscaneoSinConfirmar = "CUSTODIA_ESCANEO_SIN_CONFIRMAR";

    /// <summary>Nadie escaneó el QR a tiempo y el envío volvió a quien lo entregó.</summary>
    public const string TipoQrVencido = "CUSTODIA_QR_VENCIDO";

    /// <summary>El chofer entregó en la filial y la filial no verifica los equipos.</summary>
    public const string TipoRecepcionPendiente = "CUSTODIA_RECEPCION_PENDIENTE";

    /// <summary>Hubo un problema en el camino. Va solo a Transportación, que es quien decide.</summary>
    public const string TipoIncidenciaEnRuta = "CUSTODIA_INCIDENCIA_EN_RUTA";

    /// <summary>El chofer nuevo de un cambio en ruta confirmó sin algunos equipos.</summary>
    public const string TipoFaltanteEnCambio = "CUSTODIA_FALTANTE_EN_CAMBIO";

    /// <summary>Los avisos de custodia, que van a la filial del envío y a Transportación.</summary>
    public static readonly string[] TiposCustodia = [TipoEscaneoSinConfirmar, TipoQrVencido, TipoRecepcionPendiente];

    /// <summary>
    /// Un envío interno llegó a la sede (RECIBIDO_TRANSPORTACION) y Trámite y Archivo debe recogerlo
    /// para llevarlo a Tecnología.
    /// </summary>
    public const string TipoDisponibleParaTramite = "ENVIO_DISPONIBLE_TRAMITE";

    /// <summary>Trámite encontró equipos faltantes o dañados al recoger el envío en Transportación.</summary>
    public const string TipoFaltanteEnRecogida = "TRAMITE_FALTANTE_EN_RECOGIDA";

    /// <summary>Tecnología recibió directo desde Transportación, sin Trámite (respaldo con motivo).</summary>
    public const string TipoRecepcionSinTramite = "TRAMITE_RECEPCION_SIN_TRAMITE";

    /// <summary>
    /// Ya no se crea: antes un envío con todos sus equipos faltantes se quedaba en Transportación y
    /// se le avisaba a Tecnología que lo recibiera por respaldo. Ahora sigue su camino igual. Se
    /// conserva para los avisos que ya existen en la base (cuyo envío sí se puede recoger ahora).
    /// </summary>
    public const string TipoSinEquiposParaRecoger = "TRAMITE_SIN_EQUIPOS_PARA_RECOGER";

    /// <summary>El envío lleva demasiado tiempo en Transportación sin que Trámite lo recoja.</summary>
    public const string TipoSinRecoger = "TRAMITE_SIN_RECOGER";

    /// <summary>Trámite recogió el envío y lleva demasiado tiempo sin entregarlo en Tecnología.</summary>
    public const string TipoTrasladoDemorado = "TRAMITE_TRASLADO_DEMORADO";

    /// <summary>Transportación encontró equipos faltantes o con problema al recibir del chofer en la sede.</summary>
    public const string TipoProblemaEnRecepcionSede = "SEDE_PROBLEMA_EN_RECEPCION";

    /// <summary>El chofer entregó en la sede y Transportación no lo ha confirmado a tiempo.</summary>
    public const string TipoSedeSinConfirmar = "SEDE_SIN_CONFIRMAR";

    /// <summary>
    /// El chofer acaba de marcar la entrega en la sede: Transportación debe revisar los equipos y
    /// recibirlos con el código (o el QR) de su teléfono. Sale al momento; si nadie lo confirma a
    /// tiempo, además sale <see cref="TipoSedeSinConfirmar"/>.
    /// </summary>
    public const string TipoPorRecibirEnSede = "SEDE_POR_RECIBIR";

    /// <summary>
    /// El chofer acaba de marcar la entrega en la filial: la filial de destino debe verificar los
    /// equipos y recibirlos. Sale al momento (antes la filial solo se enteraba por la alerta de
    /// demora, <see cref="TipoRecepcionPendiente"/>, que sigue saliendo si no recibe a tiempo).
    /// </summary>
    public const string TipoPorRecibirEnFilial = "FILIAL_POR_RECIBIR";

    /// <summary>
    /// La filial recibió del chofer con equipos con incidencia: a Transportación (se rompió el tramo
    /// de su chofer) y a Tecnología (el caso del equipo sigue abierto para la vuelta siguiente).
    /// </summary>
    public const string TipoProblemaEnRecepcionFilial = "FILIAL_PROBLEMA_EN_RECEPCION";

    /// <summary>
    /// Tecnología despachó el envío hacia la filial: Transportación debe asignarle chofer. Sale al
    /// momento y queda pendiente hasta que el envío cambia de estado.
    /// </summary>
    public const string TipoPorAsignarChofer = "TRANSPORTACION_POR_ASIGNAR";

    /// <summary>
    /// Tecnología encontró equipos faltantes o con problema al recibir de Trámite y Archivo: la
    /// cadena se rompió en su tramo.
    /// </summary>
    public const string TipoProblemaEnTecnologia = "TRAMITE_PROBLEMA_EN_TECNOLOGIA";

    /// <summary>
    /// Trámite y Archivo pulsó "Entregué en Tecnología" y soporte técnico no lo ha confirmado a
    /// tiempo. Va a Tecnología (que es quien confirma) y a Trámite (que sigue respondiendo).
    /// </summary>
    public const string TipoTecnologiaSinConfirmar = "TECNOLOGIA_SIN_CONFIRMAR";

    /// <summary>
    /// Una filial sin chofer en su ruta de hoy pidió un viaje de emergencia. No es de un envío:
    /// pendiente mientras su solicitud siga sin atender y sea de hoy (RD).
    /// </summary>
    public const string TipoViajeEmergencia = "TRANSPORTACION_VIAJE_EMERGENCIA";

    public const string DestinoTecnologia = "TECNOLOGIA";
    public const string DestinoFilial = "FILIAL";
    public const string DestinoTransportacion = "TRANSPORTACION";
    public const string DestinoTramite = "TRAMITE";

    /// <summary>
    /// A Tecnología: el envío la espera. Hoy solo lo producen los envíos privados al llegar; los
    /// internos llegan a Transportación y avisan a Trámite (<see cref="DisponibleParaTramite"/>).
    /// </summary>
    public static Notificacion DisponibleParaTecnologia(Envio envio, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoDisponibleParaTecnologia,
        Titulo = "Envío disponible para retiro",
        Mensaje = $"El envío {envio.NumeroEnvio} fue recibido y está disponible para ser retirado de Transportación.",
        DestinatarioRol = DestinoTecnologia,
        FechaCreacion = fecha
    };

    /// <summary>
    /// A Tecnología: Trámite y Archivo le entregó el envío interno y falta que verifique los equipos.
    /// Mismo tipo que el de los privados, para que la campana lo cierre igual al recibir. El
    /// frontend lo reconoce por el título para abrir "Recibir de Trámite" (esEntregadoPorTramite):
    /// si se cambia, cambiarlo también allá.
    /// </summary>
    public static Notificacion DisponibleParaTecnologiaPorTramite(Envio envio, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoDisponibleParaTecnologia,
        Titulo = "Envío entregado por Trámite y Archivo",
        Mensaje = $"El envío {envio.NumeroEnvio} fue entregado en Tecnología por Trámite y Archivo y espera su verificación.",
        DestinatarioRol = DestinoTecnologia,
        FechaCreacion = fecha
    };

    /// <summary>
    /// Un envío interno llegó a la sede: Trámite y Archivo lo recoge en Transportación y lo lleva a
    /// Tecnología. Lo producen la confirmación de Transportación de lo que el chofer dejó en la sede
    /// (RecepcionSedeService, también en nombre del chofer) y la llegada de los envíos del flujo
    /// anterior, sin chofer a cargo.
    /// </summary>
    public static Notificacion DisponibleParaTramite(Envio envio, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoDisponibleParaTramite,
        Titulo = "Equipos por recoger en Transportación",
        Mensaje = $"El envío {envio.NumeroEnvio} llegó a Transportación y está listo para que Trámite y Archivo lo recoja.",
        DestinatarioRol = DestinoTramite,
        FechaCreacion = fecha
    };

    /// <summary>Problema en el camino: a Transportación, que es quien decide qué hacer.</summary>
    /// <param name="nombreTipo">El nombre del tipo según el catálogo TiposIncidencia.</param>
    public static Notificacion ProblemaEnRuta(Envio envio, string chofer, string nombreTipo, string descripcion, DateTime fecha)
    {
        var mensaje = $"El chofer {chofer} tiene un problema con {envio.NumeroEnvio} ({nombreTipo.ToLowerInvariant()}): {descripcion}";
        return new Notificacion
        {
            EnvioId = envio.EnvioId,
            Tipo = TipoIncidenciaEnRuta,
            Titulo = "Problema en el camino",
            Mensaje = mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...",
            DestinatarioRol = DestinoTransportacion,
            FechaCreacion = fecha
        };
    }

    /// <summary>El chofer nuevo no recibió el envío: vuelve al anterior y Transportación debe decidir otra vez.</summary>
    public static Notificacion CambioRechazado(int envioId, string numeroEnvio, string choferNuevo, string choferAnterior, string motivo, DateTime fecha) =>
        ATransportacion(envioId, TipoIncidenciaEnRuta, "Cambio de chofer rechazado",
            $"{choferNuevo} no recibió {numeroEnvio}: {motivo} Sigue a cargo de {choferAnterior}; Transportación debe decidir si sigue con él o pasa el envío a otro chofer.", fecha);

    /// <summary>El chofer nuevo confirmó sin algunos equipos; quedan reportados a nombre del anterior.</summary>
    public static Notificacion FaltanteEnCambio(int envioId, string numeroEnvio, string choferNuevo, string choferAnterior, string equipos, DateTime fecha) =>
        ATransportacion(envioId, TipoFaltanteEnCambio, "Faltan equipos tras el cambio de chofer",
            $"{choferNuevo} recibió {numeroEnvio} sin {equipos}. Quedan reportados como faltantes; el último responsable es {choferAnterior}.", fecha);

    /// <summary>
    /// Trámite y Archivo encontró equipos faltantes o dañados al recoger: a Transportación, que los tenía.
    /// </summary>
    /// <param name="problemas">Qué se encontró, ya contado: "1 faltante y 1 incompleto".</param>
    /// <param name="recogido">False si faltaron todos sus equipos y el envío se quedó en Transportación.</param>
    /// <param name="totalEquipos">Cuántos equipos tiene el envío (para el caso sin recoger).</param>
    public static Notificacion FaltanteEnRecogida(Envio envio, string problemas, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoFaltanteEnRecogida, "Equipos con problema al recoger",
            $"Trámite y Archivo recogió el envío {envio.NumeroEnvio}. Equipos con problema: {problemas}.", fecha);

    /// <summary>
    /// Transportación recibió del chofer en la sede con equipos faltantes, incompletos o dañados:
    /// a Transportación (y Global), porque la cadena se rompió en el tramo del chofer.
    /// </summary>
    /// <param name="resumen">Qué se encontró, ya contado: "1 faltante y 1 incompleto".</param>
    public static Notificacion ProblemaEnRecepcionSede(Envio envio, string chofer, string resumen, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoProblemaEnRecepcionSede, "Equipos con problema al recibir del chofer",
            $"Transportación recibió el envío {envio.NumeroEnvio} del chofer {chofer}. Equipos con problema: {resumen}.", fecha);

    /// <summary>
    /// A Transportación (Global lo ve sin otra fila): el chofer entregó el envío en la sede hace más
    /// de <paramref name="minutos"/> min y nadie lo ha confirmado. Sigue pendiente mientras el envío
    /// esté en PENDIENTE_RECEPCION_TRANSPORTACION.
    /// </summary>
    public static Notificacion SedeSinConfirmar(Envio envio, string chofer, int minutos, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoSedeSinConfirmar, "Entrega del chofer sin confirmar",
            $"El chofer {chofer} entregó el envío {envio.NumeroEnvio} en la sede hace más de {minutos} min y Transportación no lo ha confirmado.", fecha);

    /// <summary>
    /// A Transportación (Global lo ve sin otra fila), al momento: el chofer marcó la entrega del
    /// envío en la sede. Sigue pendiente mientras el envío esté en PENDIENTE_RECEPCION_TRANSPORTACION.
    /// </summary>
    public static Notificacion PorRecibirEnSede(Envio envio, string chofer, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoPorRecibirEnSede, "Entrega del chofer por recibir",
            $"El chofer {chofer} entregó el envío {envio.NumeroEnvio} en la sede. Transportación debe revisar los equipos y recibirlos con el código del chofer.", fecha);

    /// <summary>
    /// A la filial de destino, al momento: el chofer marcó la entrega del envío en la filial. Sigue
    /// pendiente mientras el envío esté en PENDIENTE_RECEPCION_FILIAL sin otro cambio de estado
    /// después del aviso (si Transportación deshace la entrega y el chofer la vuelve a marcar, el
    /// aviso viejo no revive: sale uno nuevo).
    /// </summary>
    public static Notificacion PorRecibirEnFilial(Envio envio, string chofer, string filial, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoPorRecibirEnFilial,
        Titulo = "Entrega del chofer por recibir",
        Mensaje = Recortar($"El chofer {chofer} entregó el envío {envio.NumeroEnvio} en {filial}. La filial debe revisar los equipos y recibirlos con el código del chofer."),
        DestinatarioRol = DestinoFilial,
        FechaCreacion = fecha
    };

    /// <summary>
    /// La filial recibió con equipos con incidencia. Una fila para <see cref="DestinoTransportacion"/>
    /// y otra para <see cref="DestinoTecnologia"/>. El envío ya terminó, así que el aviso queda a la
    /// vista por tiempo (HORAS_AVISO_PROBLEMA_TECNOLOGIA), como el problema al recibir en Tecnología.
    /// </summary>
    /// <param name="conIncidencia">Cuántos equipos se marcaron con incidencia.</param>
    /// <param name="chofer">Al recibir del chofer: quién lo trajo (el tramo donde se rompió la cadena).</param>
    /// <param name="resumen">Lo encontrado, ya contado ("1 faltante y 1 dañado"). Sin él, se cuentan equipos.</param>
    public static IEnumerable<Notificacion> ProblemaEnRecepcionFilial(
        Envio envio, string filial, int conIncidencia, DateTime fecha, string? chofer = null, string? resumen = null)
    {
        var equipos = conIncidencia == 1 ? "1 equipo con incidencia" : $"{conIncidencia} equipos con incidencia";
        var delChofer = chofer is null ? "" : $" del chofer {chofer}";
        var mensaje = Recortar(resumen is null
            ? $"{filial} recibió el envío {envio.NumeroEnvio}{delChofer} con {equipos}. El detalle está en la recepción del envío."
            : $"{filial} recibió el envío {envio.NumeroEnvio}{delChofer}. Equipos con problema: {resumen}.");
        return new[] { DestinoTransportacion, DestinoTecnologia }.Select(destino => new Notificacion
        {
            EnvioId = envio.EnvioId,
            Tipo = TipoProblemaEnRecepcionFilial,
            Titulo = "Equipos con problema al recibir en la filial",
            Mensaje = mensaje,
            DestinatarioRol = destino,
            FechaCreacion = fecha
        });
    }

    private static string Recortar(string mensaje) => mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...";

    /// <summary>
    /// A Transportación (Global lo ve sin otra fila), al momento: Tecnología despachó el envío hacia
    /// la filial y espera chofer. Pendiente mientras siga en EN_TRANSPORTACION sin otro cambio de
    /// estado después del aviso (así no revive si un chofer lo devuelve más tarde).
    /// </summary>
    public static Notificacion PorAsignarChofer(Envio envio, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoPorAsignarChofer, "Envío por asignar chofer",
            $"Tecnología entregó el envío {envio.NumeroEnvio} a Transportación, que debe asignarle un chofer para llevarlo a la filial.", fecha);

    /// <summary>
    /// Trámite y Archivo entregó el envío en Tecnología hace más de <paramref name="minutos"/> min y
    /// nadie lo ha confirmado. Se crea una vez para <see cref="DestinoTecnologia"/> y otra para
    /// <see cref="DestinoTramite"/>; sigue pendiente mientras el envío esté en ENTREGADO_TECNOLOGIA.
    /// </summary>
    /// <param name="entregadoPor">Quien estuvo frente a soporte (el que entregó en nombre de otro, si fue así).</param>
    /// <param name="destino"><see cref="DestinoTecnologia"/> o <see cref="DestinoTramite"/>.</param>
    public static Notificacion TecnologiaSinConfirmar(Envio envio, string entregadoPor, int minutos, string destino, DateTime fecha)
    {
        var mensaje = $"{entregadoPor} entregó el envío {envio.NumeroEnvio} en Tecnología hace más de {minutos} min y nadie lo ha confirmado.";
        return new Notificacion
        {
            EnvioId = envio.EnvioId,
            Tipo = TipoTecnologiaSinConfirmar,
            Titulo = "Entrega en Tecnología sin confirmar",
            Mensaje = mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...",
            DestinatarioRol = destino,
            FechaCreacion = fecha
        };
    }

    /// <summary>
    /// A Trámite y Archivo: Tecnología confirmó lo que entregó con equipos faltantes, incompletos o
    /// dañados. Queda atribuido a su tramo, como el aviso de la sede lo atribuye al del chofer.
    /// </summary>
    /// <param name="entregadoPor">Quien estuvo frente a soporte (el que entregó en nombre de otro, si fue así).</param>
    /// <param name="resumen">Qué se encontró, ya contado: "1 faltante y 1 dañado".</param>
    public static Notificacion ProblemaEnTecnologia(Envio envio, string entregadoPor, string resumen, DateTime fecha)
    {
        var mensaje = $"Tecnología recibió el envío {envio.NumeroEnvio} de {entregadoPor}. Equipos con problema: {resumen}.";
        return new Notificacion
        {
            EnvioId = envio.EnvioId,
            Tipo = TipoProblemaEnTecnologia,
            Titulo = "Equipos con problema al recibir en Tecnología",
            Mensaje = mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...",
            DestinatarioRol = DestinoTramite,
            FechaCreacion = fecha
        };
    }

    /// <summary>
    /// A Trámite y Archivo: Tecnología recibe directo desde Transportación (respaldo, con motivo),
    /// así que ese envío ya no está por recoger.
    /// </summary>
    /// <param name="motivo">El motivo, ya recortado (3–500).</param>
    public static Notificacion RecepcionSinTramite(Envio envio, string motivo, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoRecepcionSinTramite,
        Titulo = "Tecnología recibió sin Trámite",
        Mensaje = $"Tecnología está recibiendo el envío {envio.NumeroEnvio} directamente desde Transportación. Motivo: {motivo}",
        DestinatarioRol = DestinoTramite,
        FechaCreacion = fecha
    };

    /// <summary>
    /// A Trámite y Archivo: el envío lleva más de <paramref name="horas"/> h en Transportación sin
    /// que lo recoja. Solo a Trámite: el superadministrador lo ve sin otra fila y Transportación no
    /// tiene que actuar.
    /// </summary>
    public static Notificacion SinRecoger(Envio envio, int horas, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoSinRecoger,
        Titulo = "Envío sin recoger",
        Mensaje = $"El envío {envio.NumeroEnvio} lleva más de {horas} h en Transportación sin que Trámite y Archivo lo recoja.",
        DestinatarioRol = DestinoTramite,
        FechaCreacion = fecha
    };

    /// <summary>A Trámite y Archivo: quien recogió el envío lleva más de <paramref name="horas"/> h sin entregarlo en Tecnología.</summary>
    /// <param name="nombreUsuario">Quien lo recogió (<see cref="TrasladoTramite.NombreUsuario"/>).</param>
    public static Notificacion TrasladoDemorado(Envio envio, string nombreUsuario, int horas, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoTrasladoDemorado,
        Titulo = "Traslado demorado",
        Mensaje = $"El envío {envio.NumeroEnvio} lo recogió {nombreUsuario} hace más de {horas} h y no ha llegado a Tecnología.",
        DestinatarioRol = DestinoTramite,
        FechaCreacion = fecha
    };

    /// <summary>
    /// A Transportación (Global lo ve sin otra fila), al momento: una filial pidió un viaje de
    /// emergencia. Se cierra solo cuando Transportación agrega la filial al plan de hoy (la solicitud
    /// queda atendida) o cuando se acaba el día de RD.
    /// </summary>
    /// <param name="filial">El nombre de la ubicación que lo pidió.</param>
    public static Notificacion ViajeEmergencia(SolicitudViajeEmergencia s, string filial, DateTime fecha) => new()
    {
        EnvioId = null,
        SolicitudViajeEmergenciaId = s.SolicitudViajeEmergenciaId == 0 ? null : s.SolicitudViajeEmergenciaId,
        SolicitudViajeEmergencia = s,
        Tipo = TipoViajeEmergencia,
        Titulo = "Viaje de emergencia solicitado",
        Mensaje = Recortar($"{filial} pidió un viaje de emergencia: {s.Motivo}"),
        DestinatarioRol = DestinoTransportacion,
        FechaCreacion = fecha
    };

    private static Notificacion ATransportacion(int envioId, string tipo, string titulo, string mensaje, DateTime fecha) => new()
    {
        EnvioId = envioId,
        Tipo = tipo,
        Titulo = titulo,
        Mensaje = mensaje.Length <= 1000 ? mensaje : mensaje[..997] + "...",
        DestinatarioRol = DestinoTransportacion,
        FechaCreacion = fecha
    };


    /// <summary>
    /// El mismo aviso para las dos partes que deben actuar: la filial del envío (la que entregó en
    /// la ida o la que recibe en la vuelta) y Transportación. Cuál filial es la decide el envío al
    /// consultar, porque un envío tiene una sola filial en uno de sus extremos.
    /// </summary>
    public static IEnumerable<Notificacion> AFilialYTransportacion(
        int envioId, string tipo, string titulo, string mensaje, DateTime fecha) =>
        new[] { DestinoFilial, DestinoTransportacion }.Select(destino => new Notificacion
        {
            EnvioId = envioId,
            Tipo = tipo,
            Titulo = titulo,
            Mensaje = mensaje,
            DestinatarioRol = destino,
            FechaCreacion = fecha
        });
}
