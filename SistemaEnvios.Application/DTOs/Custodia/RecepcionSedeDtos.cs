using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>Un equipo del envío, tal como Transportación lo verifica al recibir del chofer.</summary>
/// <param name="Serial">Número de serie del equipo.</param>
/// <param name="Etiqueta">Código de activo (la etiqueta pegada al equipo).</param>
public sealed record EquipoSedeResponse(int EnvioEquipoId, string TipoEquipo, string? Serial, string? Etiqueta);

/// <summary>Un envío que el chofer dice haber dejado en la sede.</summary>
/// <param name="Filial">La filial de donde salió.</param>
/// <param name="EntregadoEn">Cuándo el chofer dijo que lo dejó (FechaEntregaDestino de su asignación).</param>
public sealed record EnvioSedeResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    DateTime EntregadoEn,
    IReadOnlyList<EquipoSedeResponse> Equipos);

/// <summary>
/// Lo que un chofer entregó junto en la sede: un token (QR) y un código corto para todo el lote.
/// </summary>
/// <param name="EntregadoEn">El más viejo de los envíos del lote.</param>
/// <param name="Vencido">
/// El QR y el código ya no sirven (MIN_VENCIMIENTO_CODIGO_SEDE): el lote se recibe desde la bandeja.
/// </param>
/// <param name="Token">
/// El del QR. Solo en la consulta por token o por código (quien pregunta ya lo tiene en la mano);
/// en la bandeja (pendientes) siempre nulo: el código lo muestra el chofer, no la lista.
/// </param>
/// <param name="Codigo">El código corto, con la misma regla que <paramref name="Token"/>.</param>
/// <param name="TieneCodigo">True si el lote tiene QR y código, aunque no vengan en la respuesta.</param>
/// <param name="EscaneadoPor">
/// Quién de Transportación tomó el lote (QR de un solo uso): desde entonces solo esa persona lo
/// confirma. Null mientras nadie lo ha tomado.
/// </param>
/// <param name="FechaEscaneo">Cuándo lo tomó; null mientras nadie lo ha tomado.</param>
public sealed record LoteSedeResponse(
    Guid? Token,
    string? Codigo,
    string Chofer,
    DateTime EntregadoEn,
    bool Vencido,
    IReadOnlyList<EnvioSedeResponse> Envios,
    bool TieneCodigo,
    string? EscaneadoPor = null,
    DateTime? FechaEscaneo = null);

/// <summary>Un envío que sigue en tránsito hacia la sede, para recibirlo en nombre del chofer.</summary>
public sealed record EnvioSedeEnRutaResponse(
    int EnvioId,
    string NumeroEnvio,
    string Filial,
    string Chofer,
    IReadOnlyList<EquipoSedeResponse> Equipos);

/// <summary>Bandeja de Transportación: lo que hay por confirmar en la sede y lo que aún viene en camino.</summary>
/// <param name="PorConfirmar">Lotes que los choferes dicen haber dejado, del más viejo al más nuevo.</param>
/// <param name="EnTransito">
/// Envíos EN_TRANSITO hacia la sede con un chofer a cargo: el respaldo si el chofer no pudo marcar
/// la entrega.
/// </param>
public sealed record PendientesSedeResponse(
    IReadOnlyList<LoteSedeResponse> PorConfirmar,
    IReadOnlyList<EnvioSedeEnRutaResponse> EnTransito);

/// <summary>
/// Transportación confirma lo que el chofer dejó en la sede: cada envío con todos sus equipos
/// (los mismos que recoge Trámite: Recibido, Incompleto, Dañado o Falta). Todo o nada.
/// </summary>
public sealed class RecibirEnSedeRequest
{
    public List<RecogerEnvioRequest> Envios { get; init; } = [];
    public ViaRecepcionSedeEnum Via { get; init; }

    /// <summary>El QR del chofer. Obligatorio (y vigente) en la vía Qr; en las demás no se mira.</summary>
    public Guid? Token { get; init; }

    /// <summary>Por qué se recibe en nombre del chofer (3–500, recortado). Solo en EnNombreDelChofer.</summary>
    public string? Motivo { get; init; }

    public decimal? Latitud { get; init; }
    public decimal? Longitud { get; init; }
}

/// <param name="Recibidos">Los números de los envíos que quedaron en RECIBIDO_TRANSPORTACION.</param>
public sealed record RecibirEnSedeResponse(IReadOnlyList<string> Recibidos);
