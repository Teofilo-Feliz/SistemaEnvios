namespace SistemaEnvios.Domain.Enums;

/// <summary>
/// En qué va el QR (o el código) que muestra quien entrega en la sede o en Tecnología. La pantalla
/// de quien entrega lo consulta cada pocos segundos; viaja como texto.
/// </summary>
public enum EstadoEntregaQrEnum
{
    /// <summary>Nadie lo ha tomado todavía: el QR se muestra.</summary>
    Esperando = 1,
    /// <summary>Alguien con permiso lo tomó y está verificando: el QR ya no se muestra.</summary>
    Escaneado = 2,
    /// <summary>Quien lo tomó confirmó la recepción.</summary>
    Confirmado = 3,
    /// <summary>El código venció sin que nadie lo tomara: hay que generar otro.</summary>
    Vencido = 4
}
