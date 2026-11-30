using FluentValidation;
using SistemaEnvios.Application.DTOs.Tramite;

namespace SistemaEnvios.Application.Validators.Tramite;

public sealed class EntregarTramiteRequestValidator : AbstractValidator<EntregarTramiteRequest>
{
    public EntregarTramiteRequestValidator()
    {
        RuleFor(x => x.EnvioIds).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}
