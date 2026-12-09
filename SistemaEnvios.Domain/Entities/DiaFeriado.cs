namespace SistemaEnvios.Domain.Entities;

/// <summary>
/// Un feriado de RD: ese día no cuenta para las alertas en horas aunque sea laborable. Vale para
/// la fecha completa de ese año; no se repite solo, porque en RD varios feriados se mueven de
/// fecha cada año. Lo administra el perfil Global en la sección Días laborables.
/// </summary>
public sealed class DiaFeriado : AuditoriaEntitie
{
    public int DiaFeriadoId { get; set; }

    /// <summary>Día de RD. Única: un día es feriado o no lo es.</summary>
    public DateOnly Fecha { get; set; }
    public string Nombre { get; set; } = null!;
    public byte[] RowVersion { get; set; } = [];
}
