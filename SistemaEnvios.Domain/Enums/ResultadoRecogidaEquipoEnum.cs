namespace SistemaEnvios.Domain.Enums;

/// <summary>Lo que Trámite y Archivo encontró de cada equipo al recoger un envío en Transportación.</summary>
public enum ResultadoRecogidaEquipoEnum
{
    /// <summary>El equipo está y se lleva.</summary>
    Recibido = 1,
    /// <summary>El equipo no está: queda incidencia FALTANTE.</summary>
    Falta = 2,
    /// <summary>El equipo está dañado: queda incidencia DANO, pero se lleva igual.</summary>
    Danado = 3,
    /// <summary>
    /// El equipo está pero le falta algo (la fuente, el cargador, un cable): se lleva igual y queda
    /// incidencia INCOMPLETO. No es "Falta": el equipo viaja y Tecnología lo recibe.
    /// </summary>
    Incompleto = 4
}
