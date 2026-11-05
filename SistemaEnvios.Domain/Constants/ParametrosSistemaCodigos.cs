namespace SistemaEnvios.Domain.Constants;

/// <summary>Códigos de ParametrosSistema. Los valores los edita el superadministrador.</summary>
public static class ParametrosSistemaCodigos
{
    /// <summary>Minutos desde el primer escaneo sin confirmar para alertar.</summary>
    public const string MinAlertaEscaneo = "MIN_ALERTA_ESCANEO";

    /// <summary>Horas para que venza un QR que nadie escaneó.</summary>
    public const string HorasVencimientoQr = "HORAS_VENCIMIENTO_QR";

    /// <summary>Horas desde que el chofer entregó en la filial sin que la filial reciba.</summary>
    public const string HorasAlertaRecepcionFilial = "HORAS_ALERTA_RECEPCION_FILIAL";

    /// <summary>Cada cuántos minutos se revisan alertas y vencimientos.</summary>
    public const string MinIntervaloRevisionAlertas = "MIN_INTERVALO_REVISION_ALERTAS";
}
