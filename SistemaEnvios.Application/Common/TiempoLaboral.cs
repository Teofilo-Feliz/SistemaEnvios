namespace SistemaEnvios.Application.Common;

/// <summary>
/// Los días que cuentan para las alertas medidas en horas, ya leídos de la base.
/// </summary>
/// <param name="Activo">Interruptor "Las alertas cuentan solo tiempo laboral". Apagado, todo cuenta como reloj.</param>
/// <param name="DiasLaborables">Máscara de días: bit 0 = lunes … bit 6 = domingo. Lunes a sábado = 63.</param>
/// <param name="Feriados">Días de RD que no cuentan aunque caigan en un día laborable.</param>
public sealed record CalendarioLaboral(bool Activo, int DiasLaborables, IReadOnlySet<DateOnly> Feriados);

/// <summary>
/// Tiempo laboral en hora de RD: un día laborable que no es feriado cuenta completo, de 00:00 a
/// 24:00; los demás no cuentan nada. No hay hora de entrada ni de salida porque cada área tiene la
/// suya.
/// </summary>
/// <remarks>
/// Es puro (recibe el calendario ya leído) para probarlo sin base. Con el interruptor apagado, o
/// con ningún día marcado como laborable, cuenta tiempo de reloj: una máscara en cero no puede
/// dejar las alertas sin salir nunca.
/// </remarks>
public static class TiempoLaboral
{
    /// <summary>
    /// Tope del recorrido día a día. Con un calendario normal no se llega ni cerca (las alertas
    /// miden pocas horas); solo protege de un calendario lleno de feriados.
    /// </summary>
    private const int MaxDias = 400;

    /// <summary>
    /// El instante (UTC) desde el cual hasta <paramref name="ahoraUtc"/> hay exactamente
    /// <paramref name="horas"/> de tiempo laboral. Las alertas comparan "fecha &lt;= límite" igual
    /// que con <c>ahora.AddHours(-horas)</c>: solo cambia el límite.
    /// </summary>
    public static DateTime RetrocederHorasLaborales(DateTime ahoraUtc, int horas, CalendarioLaboral cal)
    {
        if (!CuentaSoloLaboral(cal)) return ahoraUtc.AddHours(-horas);

        var pendiente = TimeSpan.FromHours(horas);
        var dia = DiaRd.De(ahoraUtc);
        // El final del tramo que falta revisar: ahora, y luego la medianoche con que empieza cada día.
        var fin = ahoraUtc;
        for (var i = 0; i < MaxDias && pendiente > TimeSpan.Zero; i++)
        {
            var inicio = DiaRd.InicioUtc(dia);
            if (EsLaborable(dia, cal))
            {
                var disponible = fin - inicio;
                if (disponible >= pendiente) return fin - pendiente;
                pendiente -= disponible;
            }
            fin = inicio;
            dia = dia.AddDays(-1);
        }
        return fin;
    }

    /// <summary>
    /// El tiempo laboral entre dos instantes UTC. Cero si <paramref name="hastaUtc"/> no es
    /// posterior a <paramref name="desdeUtc"/>.
    /// </summary>
    public static TimeSpan Transcurrido(DateTime desdeUtc, DateTime hastaUtc, CalendarioLaboral cal)
    {
        if (hastaUtc <= desdeUtc) return TimeSpan.Zero;
        if (!CuentaSoloLaboral(cal)) return hastaUtc - desdeUtc;

        var total = TimeSpan.Zero;
        var dia = DiaRd.De(hastaUtc);
        var fin = hastaUtc;
        // Acotado por el propio intervalo: un día por vuelta, hasta llegar a "desde".
        while (fin > desdeUtc)
        {
            var inicio = DiaRd.InicioUtc(dia);
            if (EsLaborable(dia, cal))
                total += fin - (inicio > desdeUtc ? inicio : desdeUtc);
            fin = inicio;
            dia = dia.AddDays(-1);
        }
        return total;
    }

    private static bool CuentaSoloLaboral(CalendarioLaboral cal) => cal.Activo && (cal.DiasLaborables & 0b111_1111) != 0;

    private static bool EsLaborable(DateOnly dia, CalendarioLaboral cal)
    {
        // DayOfWeek empieza en domingo (0); la máscara, en lunes (bit 0).
        var bit = ((int)dia.DayOfWeek + 6) % 7;
        return (cal.DiasLaborables & (1 << bit)) != 0 && !cal.Feriados.Contains(dia);
    }
}
