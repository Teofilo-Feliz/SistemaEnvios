namespace SistemaEnvios.Domain.Enums;

/// <summary>Quién dio por hecho que el chofer tiene los equipos.</summary>
public enum TipoConfirmacionChoferEnum : byte
{
    /// <summary>El propio chofer, verificando equipo por equipo.</summary>
    Chofer = 1,
    /// <summary>Transportación en nombre del chofer (sin batería, sin datos), con motivo.</summary>
    Manual = 2,
    /// <summary>Quien entregó declaró que el chofer se los llevó sin confirmar, con motivo.</summary>
    Declarada = 3
}
