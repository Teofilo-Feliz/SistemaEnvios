using FluentValidation;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;

namespace SistemaEnvios.Application.Validators.Comunes;

/// <summary>
/// La regla única del largo de un motivo o comentario obligatorio: entre el mínimo vigente
/// (<c>MIN_CARACTERES_MOTIVO</c>, Configuración → Límites de operación) y 500, contado recortado
/// ("  ab  " tiene 2). El máximo no se configura: es el tamaño de la columna.
/// </summary>
/// <remarks>
/// Sin <see cref="IReglasOperacion"/> (pruebas que crean el validador a mano) vale el mínimo de
/// siempre, 3. En el API el contenedor siempre lo inyecta. La regla es asíncrona: el validador se
/// llama con <c>ValidateAsync</c>, como hacen todos los servicios.
/// </remarks>
public static class LargoDeMotivo
{
    public const int Maximo = ParametrosSistemaPorOmision.MaxCaracteresMotivo;

    /// <param name="mensaje">El texto del error con el mínimo vigente, p. ej. <c>min => $"... (entre {min} y 500 caracteres)."</c></param>
    public static IRuleBuilderOptionsConditions<T, string?> EntreMinimoYMaximo<T>(
        this IRuleBuilder<T, string?> regla, IReglasOperacion? reglas, Func<int, string> mensaje) =>
        regla.CustomAsync(async (valor, contexto, ct) =>
        {
            var minimo = reglas is null
                ? ParametrosSistemaPorOmision.MinCaracteresMotivo
                : await reglas.MinCaracteresMotivoAsync(ct);
            var largo = valor?.Trim().Length ?? 0;
            if (largo < minimo || largo > Maximo) contexto.AddFailure(mensaje(minimo));
        });

    /// <summary>"entre {mínimo} y 500 caracteres", para armar los mensajes.</summary>
    public static string Rango(int minimo) => $"entre {minimo} y {Maximo} caracteres";
}
