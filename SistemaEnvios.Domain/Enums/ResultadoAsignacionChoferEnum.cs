namespace SistemaEnvios.Domain.Enums;

/// <summary>Cómo terminó (o en qué va) una entrega a un chofer.</summary>
public enum ResultadoAsignacionChoferEnum : byte
{
    /// <summary>Entregado al chofer, esperando su confirmación. El token del QR sirve solo aquí.</summary>
    Pendiente = 1,
    /// <summary>El chofer tiene los equipos.</summary>
    Confirmada = 2,
    /// <summary>El chofer no aceptó; el envío volvió al estado de origen.</summary>
    Rechazada = 3,
    /// <summary>Nadie escaneó el QR a tiempo; el envío volvió al estado de origen.</summary>
    Vencida = 4,
    /// <summary>Se cambió el chofer, o el envío pasó a otro chofer en un transbordo.</summary>
    Reemplazada = 5,
    /// <summary>El chofer entregó en destino y el tramo se cerró.</summary>
    Finalizada = 6
}
