namespace SistemaEnvios.Domain.Enums;

/// <summary>Cómo confirmó Tecnología lo que Trámite y Archivo entregó.</summary>
public enum ViaRecepcionTramiteEnum
{
    /// <summary>Escaneando el QR que muestra el teléfono de Trámite.</summary>
    Qr = 1,
    /// <summary>Escribiendo el código corto del lote, si la cámara no lee el QR.</summary>
    Codigo = 2,
    /// <summary>
    /// Desde la PC, sin QR ni código, con motivo. Solo para envíos de Trámite que quedaron sin
    /// traslado activo: con traslado, la entrega se prueba con el QR o el código.
    /// </summary>
    SinQr = 3
}
