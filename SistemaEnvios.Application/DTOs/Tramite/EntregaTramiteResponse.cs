namespace SistemaEnvios.Application.DTOs.Tramite;

/// <summary>
/// Lo que Trámite y Archivo muestra tras entregar en Tecnología (o al volver a mostrarlo): la
/// entrega cuenta cuando soporte técnico la confirma leyendo el QR del token o escribiendo el código.
/// </summary>
/// <param name="Entregados">Cuántos envíos tiene el lote.</param>
/// <param name="NumerosEnvio">Sus números, en el orden en que se entregaron.</param>
/// <param name="Token">Lo que lleva el QR. Uno por lote.</param>
/// <param name="Codigo">El código corto del mismo lote, para escribirlo si la cámara no lee el QR.</param>
/// <param name="VenceEn">Hasta cuándo valen el QR y el código (UTC).</param>
public sealed record EntregaTramiteResponse(
    int Entregados, IReadOnlyList<string> NumerosEnvio, Guid Token, string Codigo, DateTime VenceEn);
