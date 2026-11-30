using FluentValidation;
using SistemaEnvios.Application.DTOs.Recepciones;
namespace SistemaEnvios.Application.Validators.Recepciones;

public sealed class CrearRecepcionRequestValidator : AbstractValidator<CrearRecepcionRequest>
{
    public CrearRecepcionRequestValidator()
    {
        RuleFor(x => x.EnvioId).GreaterThan(0);
        RuleFor(x => x.TecnicoAsignadoUsuarioId).NotEqual(Guid.Empty).When(x => x.TecnicoAsignadoUsuarioId.HasValue);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
        // Solo el largo, y contado ya recortado (así se guarda). Si hace falta o no lo decide el
        // servicio: depende del estado del envío, que aquí no se conoce.
        RuleFor(x => x.MotivoSinTramite)
            .Must(m => m!.Trim().Length is >= 3 and <= 500)
            .WithMessage("El motivo debe tener entre 3 y 500 caracteres.")
            .When(x => !string.IsNullOrWhiteSpace(x.MotivoSinTramite));
    }
}
