namespace SistemaEnvios.Domain.Enums;

/// <summary>En qué va un cambio de la cola PendientesSincronizacionGlpi (tinyint).</summary>
public enum EstadoSincronizacionGlpiEnum : byte
{
    /// <summary>Por replicar en GLPI.</summary>
    Pendiente = 1,
    /// <summary>Ya replicado.</summary>
    Enviado = 2,
    /// <summary>El último intento falló (ver UltimoError e Intentos).</summary>
    Error = 3
}
