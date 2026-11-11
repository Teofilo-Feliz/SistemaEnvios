using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;

namespace SistemaEnvios.Tests.Security;

/// <summary>
/// Doble del validador de tickets para las pruebas que no van sobre GLPI. Por omisión acepta
/// todo como verificado, para que las pruebas de alcance, estados y creación sigan midiendo lo
/// suyo; quien necesite el rechazo lo construye con <see cref="QueRechaza"/>, y quien necesite
/// que GLPI no conteste, con <see cref="QueNoResponde"/>.
/// </summary>
public sealed class ValidadorTicketDePrueba(Result? rechazo = null, bool verifica = true) : IValidadorTicketGlpi
{
    public static ValidadorTicketDePrueba QueAcepta() => new();

    public static ValidadorTicketDePrueba QueRechaza(string mensaje = "El ticket no existe en la mesa de ayuda.") =>
        new(Result.Failure(mensaje, ErrorType.Validation));

    /// <summary>GLPI caído: deja pasar, pero sin haber podido verificar nada.</summary>
    public static ValidadorTicketDePrueba QueNoResponde() => new(verifica: false);

    public Task<Result<bool>> ValidarAsync(string numeroTicket, CancellationToken ct = default) =>
        Task.FromResult(Responder());

    public Task<Result<IReadOnlySet<string>>> ValidarVariosAsync(
        IReadOnlyCollection<string> numerosTicket, CancellationToken ct = default) =>
        Task.FromResult(rechazo is not null
            ? Result<IReadOnlySet<string>>.Failure(rechazo.Error!, rechazo.ErrorType)
            : Result<IReadOnlySet<string>>.Success(verifica
                ? new HashSet<string>()
                : new HashSet<string>(numerosTicket, StringComparer.Ordinal)));

    public Task<Result<bool>> ValidarParaEquipoAsync(
        string numeroTicket, string? numeroSerie, CancellationToken ct = default) =>
        Task.FromResult(Responder());

    private Result<bool> Responder() => rechazo is not null
        ? Result<bool>.Failure(rechazo.Error!, rechazo.ErrorType)
        : Result<bool>.Success(verifica);
}
