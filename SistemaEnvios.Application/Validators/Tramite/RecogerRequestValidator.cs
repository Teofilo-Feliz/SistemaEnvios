using FluentValidation;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.Validators.Tramite;

public sealed class RecogerRequestValidator : AbstractValidator<RecogerRequest>
{
    public RecogerRequestValidator()
    {
        RuleFor(x => x.Envios).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleForEach(x => x.Envios).SetValidator(new RecogerEnvioRequestValidator());
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}

public sealed class RecogerEnvioRequestValidator : AbstractValidator<RecogerEnvioRequest>
{
    public RecogerEnvioRequestValidator()
    {
        RuleFor(x => x.EnvioId).GreaterThan(0);
        // Puede ir vacía: si Transportación reportó todos los equipos como faltantes, no queda
        // ninguno que verificar y el envío se recoge igual. Que no se omita ninguno lo comprueba
        // el servicio contra los equipos pendientes del envío.
        RuleFor(x => x.Equipos).NotNull().WithMessage("Verifica los equipos del envío.");
        RuleForEach(x => x.Equipos).SetValidator(new EquipoRecogidoRequestValidator());
    }
}

public sealed class EquipoRecogidoRequestValidator : AbstractValidator<EquipoRecogidoRequest>
{
    public EquipoRecogidoRequestValidator()
    {
        RuleFor(x => x.EnvioEquipoId).GreaterThan(0);
        RuleFor(x => x.Resultado).IsInEnum();
        // Se cuenta recortado: "  ab  " no llega al mínimo.
        RuleFor(x => x.Comentario)
            .Must(c => (c?.Trim().Length ?? 0) is >= 3 and <= 500)
            .WithMessage("Describe el problema del equipo (entre 3 y 500 caracteres).")
            .When(x => x.Resultado is ResultadoRecogidaEquipoEnum.Falta or ResultadoRecogidaEquipoEnum.Danado
                or ResultadoRecogidaEquipoEnum.Incompleto);
    }
}
