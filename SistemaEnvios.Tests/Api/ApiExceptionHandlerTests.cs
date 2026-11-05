using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Api.Infrastructure;

namespace SistemaEnvios.Tests.Api;

/// <summary>
/// Que el cliente abandone la petición (recargó la página, cerró la pestaña, el navegador se
/// cansó de esperar) no es un error del servidor. Se vio en QA: cada recarga al iniciar sesión
/// dejaba un "Error interno" registrado por la consulta que quedó a medias.
/// </summary>
public sealed class ApiExceptionHandlerTests
{
    [Fact]
    public async Task ClienteSeFue_NoEsErrorNiResponde500()
    {
        var registro = new RegistroDePrueba();
        using var cancelada = new CancellationTokenSource();
        cancelada.Cancel();
        var contexto = new DefaultHttpContext { RequestAborted = cancelada.Token };

        var manejada = await new ApiExceptionHandler(registro)
            .TryHandleAsync(contexto, new OperationCanceledException(cancelada.Token), default);

        Assert.True(manejada);
        Assert.Equal(ApiExceptionHandler.ClienteCerroLaPeticion, contexto.Response.StatusCode);
        Assert.DoesNotContain(registro.Niveles, x => x >= LogLevel.Warning);
    }

    /// <summary>Una cancelación que el cliente no pidió (un tiempo de espera interno) sí es un error.</summary>
    [Fact]
    public async Task CancelacionSinQueElClienteSeFuera_SigueSiendoError()
    {
        var registro = new RegistroDePrueba();
        var contexto = new DefaultHttpContext();

        await new ApiExceptionHandler(registro).TryHandleAsync(contexto, new OperationCanceledException(), default);

        Assert.Equal(StatusCodes.Status500InternalServerError, contexto.Response.StatusCode);
        Assert.Contains(LogLevel.Error, registro.Niveles);
    }

    private sealed class RegistroDePrueba : ILogger<ApiExceptionHandler>
    {
        public List<LogLevel> Niveles { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Niveles.Add(logLevel);
    }
}
