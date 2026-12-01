namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>Pantalla principal de Trámite y Archivo.</summary>
/// <param name="PorRecoger">Envíos hacia Tecnología esperando en Transportación.</param>
/// <param name="LlevoEncima">Lo que el usuario recogió y aún no entrega.</param>
/// <param name="DeCompaneros">Lo que llevan encima otros usuarios de Trámite y Archivo.</param>
/// <param name="PorConfirmar">
/// Lo que el usuario entregó (o le entregaron en su nombre) y Tecnología aún no confirma, por lote.
/// </param>
public sealed record PendientesTramiteResponse(
    IReadOnlyList<EnvioTramiteResponse> PorRecoger,
    IReadOnlyList<EnvioTramiteResponse> LlevoEncima,
    IReadOnlyList<EnvioTramiteResponse> DeCompaneros,
    IReadOnlyList<LoteTramitePorConfirmarResponse> PorConfirmar);

/// <summary>Un lote entregado en Tecnología que espera que soporte técnico lo confirme.</summary>
/// <param name="Token">
/// El del QR. Nulo en lo entregado antes del despliegue: va un lote por envío, y para mostrar un QR
/// hay que generarlo (renovar por envío).
/// </param>
/// <param name="VenceEn">Hasta cuándo valen el QR y el código; nulo si no hay token.</param>
/// <param name="Vencido">
/// True si el código ya no vale: para volver a mostrarlo hay que renovarlo. Sin token es false (no
/// hubo código que venciera); el front lo distingue por <paramref name="Token"/> nulo.
/// </param>
/// <param name="Envios">Los envíos del lote; su <c>Desde</c> es cuándo Trámite los entregó.</param>
public sealed record LoteTramitePorConfirmarResponse(
    Guid? Token,
    string? Codigo,
    DateTime? VenceEn,
    bool Vencido,
    IReadOnlyList<EnvioTramiteResponse> Envios);

/// <param name="Desde">Desde cuándo está en la situación actual (en Transportación o recogido).</param>
/// <param name="EquiposFaltantes">
/// Equipos ya reportados como faltantes (no están en <paramref name="Equipos"/>). El envío sigue
/// igual, aunque falten todos: lo cierra Tecnología con incidencia.
/// </param>
/// <param name="LlevaNombre">Quién lo lleva encima (solo en "de compañeros").</param>
public sealed record EnvioTramiteResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    DateTime Desde,
    int EquiposFaltantes,
    string? LlevaNombre,
    IReadOnlyList<EquipoTramiteResponse> Equipos);

/// <param name="ConIncidencia">True si el equipo ya tiene una incidencia registrada.</param>
public sealed record EquipoTramiteResponse(
    int EnvioEquipoId,
    string TipoEquipo,
    string? Serial,
    string? Etiqueta,
    bool ConIncidencia);
