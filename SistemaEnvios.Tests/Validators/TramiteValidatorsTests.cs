using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Tests.Validators;

public sealed class TramiteValidatorsTests
{
    private static RecogerRequest Recoger(params EquipoRecogidoRequest[] equipos) => new()
    {
        Envios = [new RecogerEnvioRequest { EnvioId = 1, Equipos = equipos }]
    };

    [Fact]
    public void Recoger_SinEnvios_Invalido()
    {
        var resultado = new RecogerRequestValidator().Validate(new RecogerRequest());

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.ErrorMessage == "Selecciona al menos un envío.");
    }

    [Fact]
    public void Recoger_Completo_Valido()
    {
        var request = Recoger(
            new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Recibido },
            new EquipoRecogidoRequest { EnvioEquipoId = 2, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota" });

        Assert.True(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_FaltaSinComentario_Invalido()
    {
        var request = Recoger(new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Falta });

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_IncompletoSinComentario_Invalido()
    {
        // Hay que decir qué le falta: "la fuente", "el cargador"…
        var request = Recoger(new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Incompleto });

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_DanadoComentarioCorto_Invalido()
    {
        var request = Recoger(new EquipoRecogidoRequest
        {
            EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "  ab  "
        });

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_ComentarioLargo_Invalido()
    {
        var request = Recoger(new EquipoRecogidoRequest
        {
            EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = new string('x', 501)
        });

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    /// <summary>
    /// Vacía es válida: si Transportación reportó todos los equipos como faltantes, no queda ninguno
    /// que verificar y el envío se recoge igual. Que no se omita ninguno lo comprueba el servicio.
    /// </summary>
    [Fact]
    public void Recoger_EnvioSinEquipos_Valido()
    {
        Assert.True(new RecogerRequestValidator().Validate(Recoger()).IsValid);
    }

    [Fact]
    public void Recoger_EquiposNulos_Invalido()
    {
        var request = new RecogerRequest { Envios = [new RecogerEnvioRequest { EnvioId = 1, Equipos = null! }] };

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_ResultadoFueraDelEnum_Invalido()
    {
        var request = Recoger(new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = (ResultadoRecogidaEquipoEnum)9 });

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Recoger_LatitudFueraDeRango_Invalido()
    {
        var request = new RecogerRequest
        {
            Envios = [new RecogerEnvioRequest
            {
                EnvioId = 1,
                Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Recibido }]
            }],
            Latitud = 91m
        };

        Assert.False(new RecogerRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Entregar_SinEnvios_Invalido()
    {
        var resultado = new EntregarTramiteRequestValidator().Validate(new EntregarTramiteRequest());

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.ErrorMessage == "Selecciona al menos un envío.");
    }

    [Fact]
    public void Entregar_LongitudFueraDeRango_Invalido()
    {
        var request = new EntregarTramiteRequest { EnvioIds = [1], Longitud = -181m };

        Assert.False(new EntregarTramiteRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void EnNombre_SinMotivo_Invalido()
    {
        var resultado = new EntregarEnNombreRequestValidator().Validate(new EntregarEnNombreRequest { EnvioId = 1, Motivo = "   " });

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.ErrorMessage == "Indique el motivo.");
    }

    [Fact]
    public void EnNombre_Motivo500_Valido()
    {
        var request = new EntregarEnNombreRequest { EnvioId = 1, Motivo = "  " + new string('x', 500) + "  " };

        Assert.True(new EntregarEnNombreRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void EnNombre_Motivo501_Invalido()
    {
        var resultado = new EntregarEnNombreRequestValidator().Validate(
            new EntregarEnNombreRequest { EnvioId = 1, Motivo = new string('x', 501) });

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.ErrorMessage == "El motivo no puede exceder los 500 caracteres.");
    }

    [Fact]
    public void EnNombre_ConMotivo_Valido()
    {
        var request = new EntregarEnNombreRequest { EnvioId = 1, Motivo = "Compañero de vacaciones" };

        Assert.True(new EntregarEnNombreRequestValidator().Validate(request).IsValid);
    }
}
