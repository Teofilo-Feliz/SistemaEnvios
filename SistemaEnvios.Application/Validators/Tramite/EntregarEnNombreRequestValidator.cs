using FluentValidation;
using SistemaEnvios.Application.DTOs.Tramite;

namespace SistemaEnvios.Application.Validators.Tramite;

/// <summary>
/// El motivo sigue ValidarMotivo de EntregaChoferService (obligatorio, contado ya recortado), pero
/// con tope de 500 por la columna MotivoEntregaEnNombre.
/// </summary>
public sealed class EntregarEnNombreRequestValidator : AbstractValidator<EntregarEnNombreRequest>
{
    public EntregarEnNombreRequestValidator()
    {
        RuleFor(x => x.EnvioId).GreaterThan(0);
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("Indique el motivo.")
            // 500: el largo de TrasladoTramite.MotivoEntregaEnNombre en la base.
            .Must(m => m is null || m.Trim().Length <= 500).WithMessage("El motivo no puede exceder los 500 caracteres.");
    }
}
