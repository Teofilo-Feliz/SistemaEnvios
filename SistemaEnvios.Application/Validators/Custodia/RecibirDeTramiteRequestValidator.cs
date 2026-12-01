using FluentValidation;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Validators.Comunes;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Application.Validators.Custodia;

/// <summary>
/// La confirmación de Tecnología de lo que entrega Trámite y Archivo. Los equipos se validan igual
/// que en la recogida de Trámite y en la sede (Falta, Incompleto y Dañado exigen comentario).
/// </summary>
public sealed class RecibirDeTramiteRequestValidator : AbstractValidator<RecibirDeTramiteRequest>
{
    /// <param name="reglas">El mínimo vigente de motivos y comentarios. Sin él (pruebas), 3.</param>
    public RecibirDeTramiteRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.Envios).NotNull().NotEmpty().WithMessage("Selecciona al menos un envío.");
        RuleFor(x => x.Envios)
            .Must(x => x.Select(e => e?.EnvioId).Distinct().Count() == x.Count)
            .WithMessage("Cada envío solo puede ir una vez en el lote.")
            .When(x => x.Envios is { Count: > 0 });
        RuleForEach(x => x.Envios).SetValidator(new RecogerEnvioRequestValidator(reglas));
        RuleFor(x => x.Via).IsInEnum().WithMessage("La forma de recibir no es válida.");
        RuleFor(x => x.Token)
            .Must(x => x is Guid t && t != Guid.Empty).WithMessage("Falta el QR de Trámite.")
            .When(x => x.Via == ViaRecepcionTramiteEnum.Qr);
        RuleFor(x => x.Codigo)
            .Must(x => !string.IsNullOrWhiteSpace(x)).WithMessage("Falta el código de Trámite.")
            .When(x => x.Via == ViaRecepcionTramiteEnum.Codigo);
        // Se cuenta recortado: "  ab  " no llega al mínimo.
        RuleFor(x => x.Motivo)
            .EntreMinimoYMaximo(reglas, min => $"Indica por qué recibes sin el código de Trámite ({LargoDeMotivo.Rango(min)}).")
            .When(x => x.Via == ViaRecepcionTramiteEnum.SinQr);
        RuleFor(x => x.Latitud).InclusiveBetween(-90m, 90m).When(x => x.Latitud.HasValue);
        RuleFor(x => x.Longitud).InclusiveBetween(-180m, 180m).When(x => x.Longitud.HasValue);
    }
}
