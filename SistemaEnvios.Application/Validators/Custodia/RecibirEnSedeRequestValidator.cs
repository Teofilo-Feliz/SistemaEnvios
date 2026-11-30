using FluentValidation;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.Validators.Custodia;

/// <summary>
/// La confirmación de Transportación en la sede. Los equipos se validan igual que en la recogida
/// de Trámite (Falta, Incompleto y Dañado exigen comentario).
/// </summary>
public sealed class RecibirEnSedeRequestValidator : AbstractValidator<RecibirEnSedeRequest>
{
    public RecibirEnSedeRequestValidator()
    {
        RuleFor(x => x.Envios).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleForEach(x => x.Envios).SetValidator(new RecogerEnvioRequestValidator());
        RuleFor(x => x.Via).IsInEnum().WithMessage("La forma de recibir no es válida.");
        RuleFor(x => x.Token)
            .Must(x => x is Guid t && t != Guid.Empty).WithMessage("Falta el QR del chofer.")
            .When(x => x.Via == ViaRecepcionSedeEnum.Qr);
        // Se cuenta recortado: "  ab  " no llega al mínimo.
        RuleFor(x => x.Motivo)
            .Must(m => (m?.Trim().Length ?? 0) is >= 3 and <= 500)
            .WithMessage("Indica por qué recibes en nombre del chofer (entre 3 y 500 caracteres).")
            .When(x => x.Via == ViaRecepcionSedeEnum.EnNombreDelChofer);
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}
