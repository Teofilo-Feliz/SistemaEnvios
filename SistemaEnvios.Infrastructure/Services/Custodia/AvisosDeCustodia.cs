using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Los avisos que produce la custodia, en un solo sitio: la llegada a Transportación la registra
/// tanto el chofer (por lote) como el encargado (respaldo), y Tecnología debe recibir lo mismo.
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

    public const string DestinoTecnologia = "TECNOLOGIA";
    public const string DestinoFilial = "FILIAL";
    public const string DestinoTransportacion = "TRANSPORTACION";

    public static Notificacion DisponibleParaTecnologia(Envio envio, DateTime fecha) => new()
    {
        EnvioId = envio.EnvioId,
        Tipo = TipoDisponibleParaTecnologia,
        Titulo = "Envío disponible para retiro",
        Mensaje = $"El envío {envio.NumeroEnvio} fue recibido y está disponible para ser retirado de Transportación.",
        DestinatarioRol = DestinoTecnologia,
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
