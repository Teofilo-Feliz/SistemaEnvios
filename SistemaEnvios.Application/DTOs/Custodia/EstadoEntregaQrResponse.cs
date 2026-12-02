using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.DTOs.Custodia;

/// <summary>
/// Lo que ve quien entrega (el chofer en la sede, Trámite en Tecnología) mientras muestra el QR:
/// si sigue esperando, quién lo tomó y cuándo, quién confirmó, o si venció. La pantalla lo
/// consulta cada pocos segundos.
/// </summary>
/// <param name="EscaneadoPor">Nombre de quien tomó el lote; null mientras nadie lo ha tomado.</param>
/// <param name="FechaEscaneo">Cuándo lo tomó; null mientras nadie lo ha tomado.</param>
/// <param name="ConfirmadoPor">Nombre de quien confirmó la recepción; null mientras no se confirma.</param>
/// <param name="FechaConfirmacion">Cuándo se confirmó; null mientras no se confirma.</param>
/// <param name="CodigoReemplazado">
/// La pantalla preguntó con su token y el lote ya tiene otro (alguien generó otro código): el
/// código que muestra ya no sirve y debe pedir el vigente. Nunca con Confirmado.
/// </param>
public sealed record EstadoEntregaQrResponse(
    EstadoEntregaQrEnum Estado,
    string? EscaneadoPor,
    DateTime? FechaEscaneo,
    string? ConfirmadoPor,
    DateTime? FechaConfirmacion,
    bool CodigoReemplazado = false);
