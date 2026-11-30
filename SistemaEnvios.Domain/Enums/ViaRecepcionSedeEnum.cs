namespace SistemaEnvios.Domain.Enums;

/// <summary>Cómo confirmó Transportación lo que el chofer entregó en la sede.</summary>
public enum ViaRecepcionSedeEnum
{
    /// <summary>Escaneando el QR que muestra el teléfono del chofer (o escribiendo su código corto).</summary>
    Qr = 1,
    /// <summary>Desde su bandeja de "Por confirmar en la sede", con el chofer delante y sin QR.</summary>
    Bandeja = 2,
    /// <summary>Respaldo: el chofer no marcó "Entregué en la sede" y Transportación recibe en su nombre, con motivo.</summary>
    EnNombreDelChofer = 3
}
