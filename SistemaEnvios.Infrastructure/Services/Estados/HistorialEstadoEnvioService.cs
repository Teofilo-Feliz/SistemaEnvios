using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Estados;

public sealed class HistorialEstadoEnvioService(SistemaEnviosDbContext db, IAlcanceEnvios alcance) : IHistorialEstadoEnvioService
{
    public async Task<Result<PaginaResponse<HistorialEstadoEnvioResponse>>> ListarPorEnvioAsync(int envioId, ParametrosPaginaSimple request, CancellationToken cancellationToken = default)
    {
        if (!await db.Envios.AnyAsync(x => x.EnvioId == envioId, cancellationToken))
            return Result<PaginaResponse<HistorialEstadoEnvioResponse>>.Failure("El envío no existe.", ErrorType.NotFound);

        var enAlcance = await alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<PaginaResponse<HistorialEstadoEnvioResponse>>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var pagina = await db.HistorialEstadosEnvio.AsNoTracking().Where(x => x.EnvioId == envioId)
            .OrderBy(x => x.Fecha).ThenBy(x => x.HistorialEstadoEnvioId)
            .PaginarAsync(request, x => new HistorialEstadoEnvioResponse(x.HistorialEstadoEnvioId, x.EnvioId, x.EstadoEnvioId, x.NombreEstado ?? x.EstadoEnvio.Nombre, x.Fecha, x.UbicacionId, x.UsuarioId, x.Observaciones), cancellationToken);

        var devoluciones = await DevolucionesAsync(envioId, cancellationToken);
        if (devoluciones.Count == 0) return Result<PaginaResponse<HistorialEstadoEnvioResponse>>.Success(pagina);
        return Result<PaginaResponse<HistorialEstadoEnvioResponse>>.Success(pagina with
        {
            Items = [.. pagina.Items.Select(x => devoluciones.TryGetValue(x.HistorialEstadoEnvioId, out var tipo) ? x with { Devolucion = tipo } : x)]
        });
    }

    /// <summary>
    /// Los pasos en que el envío volvió a quien lo entregó porque la entrega al chofer no se
    /// completó: el paso anterior es ENTREGADO_CHOFER y este ya no lo es (la única salida de ese
    /// estado distinta de la confirmación es volver al origen). Si lo hizo el sistema, venció el
    /// QR; si lo hizo una persona, el chofer lo rechazó.
    /// </summary>
    /// <remarks>
    /// Se calcula sobre el recorrido completo y no sobre la página, para no perder el paso anterior
    /// cuando cae en la página previa. Un envío tiene pocas decenas de pasos.
    /// </remarks>
    private async Task<Dictionary<int, string>> DevolucionesAsync(int envioId, CancellationToken ct)
    {
        var recorrido = await db.HistorialEstadosEnvio.AsNoTracking()
            .Where(x => x.EnvioId == envioId)
            .OrderBy(x => x.Fecha).ThenBy(x => x.HistorialEstadoEnvioId)
            .Select(x => new { x.HistorialEstadoEnvioId, x.EstadoEnvio.Codigo, x.UsuarioId })
            .ToListAsync(ct);

        var devoluciones = new Dictionary<int, string>();
        for (var i = 1; i < recorrido.Count; i++)
        {
            var actual = recorrido[i];
            if (recorrido[i - 1].Codigo != EstadoEnvioCodigos.EntregadoAChofer
                || actual.Codigo is EstadoEnvioCodigos.RecibidoPorChofer or EstadoEnvioCodigos.EntregadoAChofer)
                continue;
            devoluciones[actual.HistorialEstadoEnvioId] = actual.UsuarioId == UsuarioSistema.Id
                ? TiposDevolucion.Vencimiento
                : TiposDevolucion.Rechazo;
        }
        return devoluciones;
    }
}
