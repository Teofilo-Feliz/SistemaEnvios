using SistemaEnvios.Domain.Entities;

namespace SistemaEnvios.Application.Interfaces.Services;

/// <summary>
/// Vínculo automático del chofer (<see cref="ChoferInterno"/>) con su usuario de AuthManager por el
/// código de empleado (claim <c>code</c>). Es la única forma de vincular: no existe vínculo a mano.
/// </summary>
public interface IVinculoChoferService
{
    /// <summary>Registra/actualiza al usuario actual como chofer y lo vincula si su código coincide. Guarda.</summary>
    Task RegistrarUsuarioActualAsync(CancellationToken ct = default);

    /// <summary>Usuario que la regla le daría al chofer (no guarda). <c>null</c> si ninguno.</summary>
    Task<UsuarioReferencia?> CandidatoAsync(ChoferInterno chofer, CancellationToken ct = default);

    /// <summary>Si el chofer está activo y sin usuario, le pone el candidato. No guarda: guarda quien llama.</summary>
    Task<UsuarioReferencia?> IntentarVincularAsync(ChoferInterno chofer, Guid modificadoPor, CancellationToken ct = default);
}
