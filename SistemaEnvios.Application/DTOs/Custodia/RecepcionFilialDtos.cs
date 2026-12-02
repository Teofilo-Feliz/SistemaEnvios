using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Un envío que el chofer dice haber dejado en la filial, o que viene en camino hacia ella.</summary>
/// <param name="Chofer">Quién lo trae (el chofer de su asignación activa); null si no viene con chofer.</param>
/// <param name="EntregadoEn">Cuándo el chofer dijo que lo dejó; null si todavía no lo marcó.</param>
/// <param name="EquiposFaltantes">
/// Equipos ya reportados como faltantes en un tramo anterior: no se piden (no los tiene nadie) y
/// entran con incidencia.
/// </param>
public sealed record EnvioFilialResponse(
    int EnvioId,
    string NumeroEnvio,
    string? Chofer,
    DateTime? EntregadoEn,
    IReadOnlyList<EquipoSedeResponse> Equipos,
    int EquiposFaltantes = 0);

/// <summary>
/// Lo que un chofer entregó junto en la filial: un token (QR) y un código corto para todo el lote.
/// Mismas reglas que <see cref="LoteSedeResponse"/>.
/// </summary>
/// <param name="Filial">La filial de destino del lote.</param>
/// <param name="Token">Solo en la consulta por token o por código; en la bandeja, siempre nulo.</param>
/// <param name="Codigo">El código corto, con la misma regla que <paramref name="Token"/>.</param>
/// <param name="Vencido">El QR y el código ya no sirven (MIN_VENCIMIENTO_CODIGO_FILIAL).</param>
/// <param name="TieneCodigo">
/// True si el lote tiene QR y código, aunque no vengan en la respuesta. False en lo que el chofer
/// entregó antes de esta versión: se recibe sin código, con motivo, o el chofer genera uno.
/// </param>
/// <param name="EscaneadoPor">Quién de la filial tomó el lote; null mientras nadie lo ha tomado.</param>
public sealed record LoteFilialResponse(
    Guid? Token,
    string? Codigo,
    string Chofer,
    string Filial,
    DateTime EntregadoEn,
    bool Vencido,
    IReadOnlyList<EnvioFilialResponse> Envios,
    bool TieneCodigo,
    string? EscaneadoPor = null,
    DateTime? FechaEscaneo = null);

/// <summary>Bandeja de la filial: lo que el chofer dejó por confirmar y lo que aún viene en camino.</summary>
/// <param name="PorConfirmar">Lotes que los choferes dicen haber dejado, del más viejo al más nuevo.</param>
/// <param name="EnTransito">
/// Envíos EN_TRANSITO hacia la filial: si llegaron y el chofer no marcó la entrega, se reciben sin
/// código, con motivo.
/// </param>
public sealed record PendientesFilialResponse(
    IReadOnlyList<LoteFilialResponse> PorConfirmar,
    IReadOnlyList<EnvioFilialResponse> EnTransito);

/// <summary>
/// La filial confirma lo que el chofer le dejó: cada envío con todos sus equipos por verificar
/// (Recibido, Incompleto, Dañado o Falta, como en la sede). Todo o nada.
/// </summary>
public sealed class RecibirEnFilialRequest
{
    public List<RecogerEnvioRequest> Envios { get; init; } = [];
    public ViaRecepcionFilialEnum Via { get; init; }

    /// <summary>El del lote. Obligatorio (y vigente) en Qr y Codigo: el código abre el lote y su token lo confirma.</summary>
    public Guid? Token { get; init; }

    /// <summary>Por qué se recibe sin QR ni código (mínimo configurable–500, recortado). Solo en SinQr.</summary>
    public string? Motivo { get; init; }

    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <param name="Recibidos">Los números de los envíos que quedaron recibidos en la filial.</param>
public sealed record RecibirEnFilialResponse(IReadOnlyList<string> Recibidos);
