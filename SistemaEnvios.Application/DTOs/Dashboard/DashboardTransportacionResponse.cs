namespace SistemaEnvios.Application.DTOs.Dashboard;

/// <summary>
/// Totales de la operación de Transportación, contados en la base. La pantalla los dibuja tal
/// cual: no recibe envíos para contarlos por su cuenta.
/// </summary>
public sealed record DashboardTransportacionResponse(
    IReadOnlyCollection<DashboardEtapaPoint> PorEtapa,
    IReadOnlyCollection<DashboardLabelValue> PorTipoTransporte,
    int TotalEnEtapas);

/// <summary>
/// El total se abre por dirección porque "en tránsito" son dos tarjetas distintas en la
/// pantalla: hacia Tecnología y hacia la filial.
/// </summary>
/// <param name="Atencion">De <paramref name="Total"/>, cuántos pasaron el tiempo de Atención de la etapa sin llegar al de Atrasado.</param>
/// <param name="Atrasados">De <paramref name="Total"/>, cuántos pasaron el tiempo de Atrasado. Cero en una etapa sin tiempos.</param>
public sealed record DashboardEtapaPoint(string Codigo, string Nombre, int Direccion, int Total, int Atencion = 0, int Atrasados = 0);
