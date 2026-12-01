using FluentValidation;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Validators.Comunes;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.Validators.Tramite;

public sealed class RecogerRequestValidator : AbstractValidator<RecogerRequest>
{
    /// <param name="reglas">El mínimo vigente de motivos y comentarios. Sin él (pruebas), 3.</param>
    public RecogerRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.Envios).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleForEach(x => x.Envios).SetValidator(new RecogerEnvioRequestValidator(reglas));
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}

public sealed class RecogerEnvioRequestValidator : AbstractValidator<RecogerEnvioRequest>
{
    public RecogerEnvioRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.EnvioId).GreaterThan(0);
        // Puede ir vacía: si Transportación reportó todos los equipos como faltantes, no queda
        // ninguno que verificar y el envío se recoge igual. Que no se omita ninguno lo comprueba
        // el servicio contra los equipos pendientes del envío.
        RuleFor(x => x.Equipos).NotNull().WithMessage("Verifica los equipos del envío.");
        RuleForEach(x => x.Equipos).SetValidator(new EquipoRecogidoRequestValidator(reglas));
    }
}

public sealed class EquipoRecogidoRequestValidator : AbstractValidator<EquipoRecogidoRequest>
{
    public EquipoRecogidoRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.EnvioEquipoId).GreaterThan(0);
        RuleFor(x => x.Resultado).IsInEnum();
        // Se cuenta recortado: "  ab  " no llega al mínimo.
        RuleFor(x => x.Comentario)
            .EntreMinimoYMaximo(reglas, min => $"Describe el problema del equipo ({LargoDeMotivo.Rango(min)}).")
            .When(x => x.Resultado is ResultadoRecogidaEquipoEnum.Falta or ResultadoRecogidaEquipoEnum.Danado
                or ResultadoRecogidaEquipoEnum.Incompleto);
    }
}
