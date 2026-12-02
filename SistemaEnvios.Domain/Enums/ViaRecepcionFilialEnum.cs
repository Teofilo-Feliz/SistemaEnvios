namespace SistemaEnvios.Domain.Enums;

/// <summary>Cómo confirmó la filial lo que el chofer le entregó.</summary>
public enum ViaRecepcionFilialEnum
{
    /// <summary>Escaneando el QR que muestra el teléfono del chofer.</summary>
    Qr = 1,
    /// <summary>Escribiendo el código corto del lote que muestra el chofer, si la cámara no lee el QR.</summary>
    Codigo = 2,
    /// <summary>
    /// Sin QR ni código, con motivo: el chofer no puede mostrarlo (sin batería, sin datos), el código
    /// venció, o el chofer no marcó la entrega y el envío sigue en tránsito.
    /// </summary>
    SinQr = 3
}
