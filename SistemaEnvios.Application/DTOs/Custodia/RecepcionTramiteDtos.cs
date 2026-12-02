using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Un equipo del envío, tal como soporte técnico lo verifica al recibir de Trámite y Archivo.</summary>
/// <param name="Serial">Número de serie del equipo.</param>
/// <param name="Etiqueta">Código de activo (la etiqueta pegada al equipo).</param>
/// <param name="ProblemaConocido">
/// La descripción de la incidencia DANO o INCOMPLETO más reciente del equipo, si ya la tenía de un
/// tramo anterior: la pantalla lo pre-marca para que soporte no tenga que volver a escribirlo.
/// </param>
/// <param name="ProblemaConocidoTipo">
/// El tipo de esa incidencia ("DANO" o "INCOMPLETO"; null si no hay): con él la pantalla elige
/// Dañado o Incompleto, porque la descripción puede ser texto libre.
/// </param>
public sealed record EquipoTramiteRecepcionResponse(
    int EnvioEquipoId,
    string TipoEquipo,
    string? Serial,
    string? Etiqueta,
    string? ProblemaConocido,
    string? ProblemaConocidoTipo);

/// <summary>Un envío que Trámite y Archivo entregó (o lleva encima) para Tecnología.</summary>
/// <param name="Filial">La filial de donde salió.</param>
/// <param name="EntregadoPor">
/// Quien está frente a soporte: quien entregó en nombre de otro, si fue así; si no, quien lo recogió.
/// </param>
/// <param name="EntregadoEn">Cuándo Trámite dijo que lo dejó; null si todavía no lo marcó.</param>
/// <param name="EquiposFaltantes">
/// Los equipos ya reportados como faltantes en un tramo anterior: no se verifican (no están en
/// <paramref name="Equipos"/>), pero entran a la recepción con incidencia.
/// </param>
/// <param name="Equipos">Los que soporte tiene que verificar uno por uno.</param>
public sealed record EnvioTramiteRecepcionResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    string EntregadoPor,
    DateTime? EntregadoEn,
    int EquiposFaltantes,
    IReadOnlyList<EquipoTramiteRecepcionResponse> Equipos);

/// <summary>
/// Lo que Trámite y Archivo entregó junto en Tecnología: un token (QR) y un código corto para todo
/// el lote. Lo entregado antes del despliegue no tiene token y va un lote por envío.
/// </summary>
/// <param name="EntregadoEn">El más viejo de los envíos del lote.</param>
/// <param name="Vencido">
/// El QR y el código ya no sirven (MIN_VENCIMIENTO_CODIGO_TECNOLOGIA) o nunca los hubo: soporte le
/// pide a Trámite que genere uno nuevo (quien entregó, el dueño del traslado o Global). Sin código
/// no se recibe: la vía SinQr es solo para envíos sin traslado activo.
/// </param>
/// <param name="Token">
/// El del QR. Solo en la consulta por token o por código (quien pregunta ya lo tiene en la mano);
/// en la bandeja (pendientes) siempre nulo: si soporte pudiera leerlo ahí, confirmaría sin que
/// Trámite se lo mostrara.
/// </param>
/// <param name="Codigo">El código corto, con la misma regla que <paramref name="Token"/>.</param>
/// <param name="TieneCodigo">True si el lote tiene QR y código, aunque no vengan en la respuesta.</param>
/// <param name="EscaneadoPor">
/// Quién de Tecnología tomó el lote (QR de un solo uso): solo esa persona puede confirmarlo. Null
/// mientras nadie lo ha tomado, o si el código ya venció (la toma termina con él).
/// </param>
/// <param name="FechaEscaneo">Cuándo lo tomó; null igual que <paramref name="EscaneadoPor"/>.</param>
public sealed record LoteTramiteRecepcionResponse(
    Guid? Token,
    string? Codigo,
    string EntregadoPor,
    DateTime? EntregadoEn,
    bool Vencido,
    IReadOnlyList<EnvioTramiteRecepcionResponse> Envios,
    bool TieneCodigo,
    string? EscaneadoPor = null,
    DateTime? FechaEscaneo = null);

/// <summary>Bandeja de soporte técnico: lo que Trámite y Archivo trae a Tecnología.</summary>
/// <param name="PorConfirmar">
/// Lotes en ENTREGADO_TECNOLOGIA que Trámite dice haber dejado, del más viejo al más nuevo.
/// </param>
/// <param name="SinDeclarar">
/// Envíos de Trámite (ENTREGADO_TECNOLOGIA o RECIBIDO_TRAMITE_ARCHIVO) que quedaron sin traslado
/// activo (dato viejo o movido a mano): no hay código ni nadie de Trámite que lo genere, así que se
/// reciben sin él (vía SinQr, con motivo). Lo que Trámite trajo sin marcar la entrega no sale aquí:
/// no se recibe hasta que pulse "Entregué" y muestre su código.
/// </param>
public sealed record PendientesTramiteRecepcionResponse(
    IReadOnlyList<LoteTramiteRecepcionResponse> PorConfirmar,
    IReadOnlyList<EnvioTramiteRecepcionResponse> SinDeclarar);

/// <summary>
/// Soporte técnico confirma lo que Trámite y Archivo entregó: cada envío con sus equipos por
/// verificar (Recibido, Incompleto, Dañado o Falta; los ya reportados faltantes no van). Todo o nada.
/// </summary>
public sealed class RecibirDeTramiteRequest
{
    public List<RecogerEnvioRequest> Envios { get; init; } = [];
    public ViaRecepcionTramiteEnum Via { get; init; }

    /// <summary>El QR que muestra el teléfono de Trámite. Obligatorio (y vigente) en la vía Qr.</summary>
    public Guid? Token { get; init; }

    /// <summary>El código corto del lote. Obligatorio (y vigente) en la vía Codigo.</summary>
    public string? Codigo { get; init; }

    /// <summary>
    /// Por qué se recibe sin el código de Trámite (3–500, recortado). Solo en SinQr, que solo admite
    /// envíos sin traslado activo.
    /// </summary>
    public string? Motivo { get; init; }

    /// <summary>
    /// Los equipos (EnvioEquipoId) que soporte confirmó con el problema que ya traían de un tramo
    /// anterior, sin cambiar ni el resultado ni el texto. No son un problema nuevo: no se culpa a
    /// Trámite ni se duplica la incidencia. El servidor lo comprueba (el equipo tiene que tener esa
    /// incidencia DANO o INCOMPLETO, del mismo tipo que el resultado); si no, cuenta como problema
    /// nuevo. Va aparte de los equipos porque <see cref="EquipoRecogidoRequest"/> es compartido con
    /// la sede y la recogida de Trámite, donde esto no aplica.
    /// </summary>
    public List<int>? EquiposConProblemaConocido { get; init; }

    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <param name="Recibidos">
/// Los números de los envíos que quedaron recibidos por Tecnología (con o sin incidencia).
/// </param>
public sealed record RecibirDeTramiteResponse(IReadOnlyList<string> Recibidos);
