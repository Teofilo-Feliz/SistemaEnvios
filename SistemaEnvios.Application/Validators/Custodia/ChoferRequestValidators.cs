using FluentValidation;
using SistemaEnvios.Application.DTOs.Custodia;

namespace SistemaEnvios.Application.Validators.Custodia;

public sealed class ConfirmarEntregaRequestValidator : AbstractValidator<ConfirmarEntregaRequest>
{
    public ConfirmarEntregaRequestValidator()
    {
        RuleFor(x => x.EnvioEquipoIds).NotNull().NotEmpty().WithMessage("Debes verificar todos los equipos del envío.");
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}

public sealed class RechazarEntregaRequestValidator : AbstractValidator<RechazarEntregaRequest>
{
    public RechazarEntregaRequestValidator()
    {
        RuleFor(x => x.Motivo)
            .Must(x => !string.IsNullOrWhiteSpace(x)).WithMessage("Indica por qué no recibes el envío.")
            .MaximumLength(2000);
        RuleFor(x => x.EnvioEquipoIdsFaltantes).NotNull();
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}
