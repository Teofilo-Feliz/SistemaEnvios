namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Lo común de la toma de un QR de un solo uso en la sede y en Tecnología: el primer escaneo (o
/// código escrito) de alguien con permiso toma el lote, y desde entonces solo esa persona puede
/// confirmarlo.
/// </summary>
internal static class EscaneoQr
{
    /// <summary>Lo que lee quien intenta abrir o confirmar un lote que otra persona ya tomó (409).</summary>
    public static string YaLoEstaRecibiendo(string nombre) => $"Ya lo está recibiendo {nombre}.";
}
