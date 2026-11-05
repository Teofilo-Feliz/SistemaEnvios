using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SistemaEnvios.Api.Infrastructure;
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// "El cliente cerró la petición" (código de nginx, sin equivalente estándar). Nadie lo lee:
    /// el navegador ya se fue. Sirve para que los registros no lo cuenten como un 500.
    /// </summary>
    public const int ClienteCerroLaPeticion = 499;

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        // El navegador abandonó la petición (recargó, cerró la pestaña, se cansó de esperar) y la
        // consulta en curso se canceló con él. No es un error del servidor y no hay a quién
        // responderle. Registrarlo como error llenaba los registros de falsos 500 en cada recarga.
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Petición cancelada por el cliente: {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = ClienteCerroLaPeticion;
            return true;
        }

        // Solo la concurrencia real es un 409. Un NOT NULL o una clave foránea violada es un
        // bug: reportarlo como conflicto invita al usuario a reintentar algo que nunca va a salir.
        var conflict = exception is DbUpdateConcurrencyException;
        var status = conflict ? StatusCodes.Status409Conflict : StatusCodes.Status500InternalServerError;
        var traceId = context.TraceIdentifier;
        logger.LogError(exception, "Error procesando solicitud. TraceId {TraceId}", traceId);
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = conflict ? "Conflicto de concurrencia" : "Error interno",
            Detail = conflict ? "Los datos fueron modificados por otra operación. Actualice e intente nuevamente." : $"Ocurrió un error inesperado. Referencia: {traceId}"
        }, ct);
        return true;
    }
}
