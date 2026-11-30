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
    /// Trámite reportó todos los equipos del envío como faltantes: no lo recoge y le toca a
    /// Tecnología recibirlo por respaldo, con incidencia.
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
    /// Mismo tipo que el de los privados, para que la campana lo cierre igual al recibir.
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
            $"{choferNuevo} no recibió {numeroEnvio}: {motivo} Sigue a cargo de {choferAnterior}; decide si sigue o lo pasas a otro chofer.", fecha);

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
    public static Notificacion FaltanteEnRecogida(Envio envio, string problemas, bool recogido, int totalEquipos, DateTime fecha) =>
        ATransportacion(envio.EnvioId, TipoFaltanteEnRecogida, "Equipos con problema al recoger",
            recogido
                ? $"Trámite y Archivo recogió el envío {envio.NumeroEnvio}. Equipos con problema: {problemas}."
                : $"Trámite y Archivo no recogió el envío {envio.NumeroEnvio}: faltaron sus {totalEquipos} equipo(s).", fecha);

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
    /// A Tecnología: no se encontró ninguno de los equipos del envío en Transportación (al recogerlo
    /// Trámite y Archivo, o al recibirlo Transportación del chofer), así que nadie de Trámite
    /// responde por él. Lo cierra Tecnología recibiéndolo por respaldo. Sigue pendiente mientras el
    /// envío esté en RECIBIDO_TRANSPORTACION (la regla general de los avisos a Tecnología en
    /// NotificacionService).
    /// </summary>
    /// <param name="reportadoPor">Quién lo encontró: "Trámite y Archivo" o "Transportación".</param>
    public static Notificacion SinEquiposParaRecogerATecnologia(Envio envio, string reportadoPor, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoSinEquiposParaRecoger,
        Titulo = "Envío sin equipos para recoger",
        Mensaje = $"{reportadoPor} reportó que el envío {envio.NumeroEnvio} no tiene ninguno de sus equipos en Transportación. " +
            "Recíbelo en Tecnología → En revisión, sección «Sin recoger por Trámite», para cerrarlo con incidencia.",
        DestinatarioRol = DestinoTecnologia,
        FechaCreacion = fecha
    };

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
