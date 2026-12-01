using FluentValidation;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Validators.Comunes;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.Validators.Custodia;

/// <summary>
/// La confirmación de Transportación en la sede. Los equipos se validan igual que en la recogida
/// de Trámite (Falta, Incompleto y Dañado exigen comentario).
/// </summary>
public sealed class RecibirEnSedeRequestValidator : AbstractValidator<RecibirEnSedeRequest>
{
    /// <param name="reglas">El mínimo vigente de motivos y comentarios. Sin él (pruebas), 3.</param>
    public RecibirEnSedeRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.Envios).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleForEach(x => x.Envios).SetValidator(new RecogerEnvioRequestValidator(reglas));
        RuleFor(x => x.Via).IsInEnum().WithMessage("La forma de recibir no es válida.");
        RuleFor(x => x.Token)
            .Must(x => x is Guid t && t != Guid.Empty).WithMessage("Falta el QR del chofer.")
            .When(x => x.Via == ViaRecepcionSedeEnum.Qr);
        // Se cuenta recortado: "  ab  " no llega al mínimo.
        RuleFor(x => x.Motivo)
            .EntreMinimoYMaximo(reglas, min => $"Indica por qué recibes en nombre del chofer ({LargoDeMotivo.Rango(min)}).")
            .When(x => x.Via == ViaRecepcionSedeEnum.EnNombreDelChofer);
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}
