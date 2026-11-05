using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Api.Infrastructure;

namespace SistemaEnvios.Tests.Infrastructure;

/// <summary>
/// Con GLPI caído en QA, el interruptor Glpi:OmitirValidacion responde al instante en vez de
/// esperar los reintentos: todo ticket pasa y ninguno trae equipo (se escribe a mano).
/// </summary>
public sealed class GlpiOmitidoParaPruebasTests
{
    private static readonly GlpiOmitidoParaPruebas Omitido = new(NullLogger<GlpiOmitidoParaPruebas>.Instance);

    [Fact]
    public async Task ValidarTicket_SiemprePasa()
    {
        Assert.True((await Omitido.ValidarAsync("123")).IsSuccess);
        Assert.True((await Omitido.ValidarVariosAsync(["1", "2"])).IsSuccess);
        Assert.True((await Omitido.ValidarParaEquipoAsync("1", "SN-1")).IsSuccess);
    }

    [Fact]
    public async Task EquipoDelTicket_VieneSinEquipoParaEscribirloAMano()
    {
        var r = await Omitido.ObtenerAsync("4521");

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(4521, r.Value!.Ticket);
        Assert.Null(r.Value.Equipo);
    }

    [Fact]
    public async Task EquipoDelTicket_NoNumerico_ErrorDeValidacion()
    {
        var r = await Omitido.ObtenerAsync("abc");

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Validation, r.ErrorType);
    }
}
