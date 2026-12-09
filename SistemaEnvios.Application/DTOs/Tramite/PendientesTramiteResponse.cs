namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Pantalla principal de Trámite y Archivo.</summary>
/// <param name="PorRecoger">Envíos hacia Tecnología esperando en Transportación.</param>
/// <param name="LlevoEncima">Lo que el usuario recogió y aún no entrega.</param>
/// <param name="DeCompaneros">Lo que llevan encima otros usuarios de Trámite y Archivo.</param>
/// <param name="PorConfirmar">
/// Lo que el usuario entregó (o le entregaron en su nombre) y Tecnología aún no confirma, por lote.
/// Global (superadministrador) ve todos los lotes por confirmar, de cualquiera, para poder
/// refrescar su código.
/// </param>
public sealed record PendientesTramiteResponse(
    IReadOnlyList<EnvioTramiteResponse> PorRecoger,
    IReadOnlyList<EnvioTramiteResponse> LlevoEncima,
    IReadOnlyList<EnvioTramiteResponse> DeCompaneros,
    IReadOnlyList<LoteTramitePorConfirmarResponse> PorConfirmar);

/// <summary>Un lote entregado en Tecnología que espera que soporte técnico lo confirme.</summary>
/// <param name="Token">
/// El del QR. Nulo en lo entregado antes del despliegue: va un lote por envío, y para mostrar un QR
/// hay que generarlo (renovar por envío). También nulo, igual que <paramref name="Codigo"/>, en los
/// lotes que Global ve sin haberlos recogido ni entregado: con el código, cualquiera con permiso de
/// recibir en Tecnología confirmaría sin que Trámite lo mostrara. Si lo necesita, lo pide al renovar
/// (queda registrado como CODIGO_REGENERADO).
/// </param>
/// <param name="TieneCodigo">
/// True si el lote tiene QR y código, aunque no vengan en la respuesta: la pantalla decide con esto
/// entre "Mostrar código" y "Generar código nuevo".
/// </param>
/// <param name="VenceEn">Hasta cuándo valen el QR y el código; nulo si no hay token.</param>
/// <param name="Vencido">
/// True si el código ya no vale: para volver a mostrarlo hay que renovarlo. Sin token es false (no
/// hubo código que venciera); el front lo distingue por <paramref name="TieneCodigo"/>.
/// </param>
/// <param name="Envios">Los envíos del lote; su <c>Desde</c> es cuándo Trámite los entregó.</param>
/// <param name="EntregadoPor">
/// Quien está frente a soporte (quien entregó en nombre de otro, si fue así; si no, quien lo
/// recogió), con el mismo nombre que ve Tecnología. Sirve a Global, que ve los lotes de todos.
/// </param>
/// <param name="EscaneadoPor">
/// Quién de Tecnología tomó el lote (QR de un solo uso). Mientras haya toma, <paramref name="Codigo"/>
/// es nulo y la pantalla no dibuja el QR; el token se conserva (es la clave del lote y la ruta de
/// renovar). Null si nadie lo tomó o si el código ya venció (la toma termina con él).
/// </param>
/// <param name="FechaEscaneo">Cuándo lo tomó; null igual que <paramref name="EscaneadoPor"/>.</param>
public sealed record LoteTramitePorConfirmarResponse(
    Guid? Token,
    string? Codigo,
    DateTime? VenceEn,
    bool Vencido,
    IReadOnlyList<EnvioTramiteResponse> Envios,
    string EntregadoPor,
    bool TieneCodigo,
    string? EscaneadoPor = null,
    DateTime? FechaEscaneo = null);

/// <param name="Desde">Desde cuándo está en la situación actual (en Transportación o recogido).</param>
/// <param name="EquiposFaltantes">
/// Equipos ya reportados como faltantes (no están en <paramref name="Equipos"/>). El envío sigue
/// igual, aunque falten todos: lo cierra Tecnología con incidencia.
/// </param>
/// <param name="LlevaNombre">Quién lo lleva encima (solo en "de compañeros").</param>
/// <param name="Semaforo">Tiempo objetivo de la etapa: "ATENCION", "ATRASADO" o null (a tiempo o sin tiempos).</param>
/// <param name="HorasEnEtapa">Horas enteras desde la última entrada al estado actual (laborales si el interruptor está encendido).</param>
public sealed record EnvioTramiteResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    DateTime Desde,
    int EquiposFaltantes,
    string? LlevaNombre,
    IReadOnlyList<EquipoTramiteResponse> Equipos,
    string? Semaforo = null,
    int? HorasEnEtapa = null);

/// <param name="ConIncidencia">True si el equipo ya tiene una incidencia registrada.</param>
public sealed record EquipoTramiteResponse(
    int EnvioEquipoId,
    string TipoEquipo,
    string? Serial,
    string? Etiqueta,
    bool ConIncidencia);
