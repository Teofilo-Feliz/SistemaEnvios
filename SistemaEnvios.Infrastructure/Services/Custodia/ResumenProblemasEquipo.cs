using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// "1 faltante, 1 incompleto y 2 dañados": lo que se encontró al verificar los equipos, para el
/// aviso y el evento. Lo usan la recogida de Trámite y la recepción de Transportación en la sede.
/// </summary>
internal static class ResumenProblemasEquipo
{
    public static string Texto(IReadOnlyCollection<EquipoRecogidoRequest> problemas)
    {
        string Parte(ResultadoRecogidaEquipoEnum resultado, string uno, string varios)
        {
            var n = problemas.Count(x => x.Resultado == resultado);
            return n == 0 ? "" : $"{n} {(n == 1 ? uno : varios)}";
        }
        var partes = new[]
        {
            Parte(ResultadoRecogidaEquipoEnum.Falta, "faltante", "faltantes"),
            Parte(ResultadoRecogidaEquipoEnum.Incompleto, "incompleto", "incompletos"),
            Parte(ResultadoRecogidaEquipoEnum.Danado, "dañado", "dañados")
        }.Where(x => x.Length > 0).ToList();
        return partes.Count == 1 ? partes[0] : $"{string.Join(", ", partes[..^1])} y {partes[^1]}";
    }
}
