namespace SistemaEnvios.Application.Common;

/// <summary>
/// El día de República Dominicana, en un solo lugar.
/// </summary>
/// <remarks>
/// República Dominicana no tiene horario de verano: siempre UTC−4. Todo lo que diga "hoy" (el plan
/// del día de los choferes, el monitor de custodia) lo cuenta con este día, nunca con el día UTC ni
/// con <see cref="DateTime.Today"/> del servidor: entre las 8 p. m. y la medianoche de RD el día
/// UTC ya es el siguiente.
/// </remarks>
public static class DiaRd
{
    /// <summary>Hora de RD = hora UTC + <see cref="Desfase"/>.</summary>
    public static readonly TimeSpan Desfase = TimeSpan.FromHours(-4);

    /// <summary>El día de RD en que cae un instante UTC.</summary>
    public static DateOnly De(DateTime utc) => DateOnly.FromDateTime((utc + Desfase).Date);

    /// <summary>Hoy en RD según el reloj.</summary>
    public static DateOnly Hoy(TimeProvider reloj) => De(reloj.GetUtcNow().UtcDateTime);

    /// <summary>La medianoche con que empieza ese día en RD, expresada en UTC (Kind Utc).</summary>
    public static DateTime InicioUtc(DateOnly dia) =>
        DateTime.SpecifyKind(dia.ToDateTime(TimeOnly.MinValue) - Desfase, DateTimeKind.Utc);
}
