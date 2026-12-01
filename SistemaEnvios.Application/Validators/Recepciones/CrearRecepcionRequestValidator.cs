using FluentValidation;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Validators.Comunes;
namespace SistemaEnvios.Application.Validators.Recepciones;

public sealed class CrearRecepcionRequestValidator : AbstractValidator<CrearRecepcionRequest>
{
    /// <param name="reglas">El mínimo vigente de motivos y comentarios. Sin él (pruebas), 3.</param>
    public CrearRecepcionRequestValidator(IReglasOperacion? reglas = null)
    {
        RuleFor(x => x.EnvioId).GreaterThan(0);
        RuleFor(x => x.TecnicoAsignadoUsuarioId).NotEqual(Guid.Empty).When(x => x.TecnicoAsignadoUsuarioId.HasValue);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
        // Solo el largo, y contado ya recortado (así se guarda). Si hace falta o no lo decide el
        // servicio: depende del estado del envío, que aquí no se conoce.
        RuleFor(x => x.MotivoSinTramite)
            .EntreMinimoYMaximo(reglas, min => $"El motivo debe tener {LargoDeMotivo.Rango(min)}.")
            .When(x => !string.IsNullOrWhiteSpace(x.MotivoSinTramite));
    }
}
