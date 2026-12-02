using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La recepción la registra quien tiene los equipos delante: la filial de destino en la vuelta y
/// Tecnología en la ida. Registrarla desde otro sitio cerraría la custodia del chofer sin que nadie
/// en destino viera los equipos. Global (administración) puede siempre.
/// </summary>
public sealed class RecepcionPorQuienRecibeTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-00000000000b");

    [Fact]
    public async Task Vuelta_Transportacion_NoRegistraLaRecepcionDeLaFilial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial, equipos: 1);

        var r = await Recepciones(db, Transportacion()).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task Ida_LaFilialDeOrigen_NoRegistraLaRecepcionDeTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, equipos: 1);

        var r = await Recepciones(db, Filial()).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    /// <summary>La filial de destino lo recibe, pero del chofer: en «Recibir envíos», no en la pantalla de recepciones.</summary>
    [Fact]
    public async Task Vuelta_LaFilialDeDestino_SiRegistraSuRecepcion_DelChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial, equipos: 1);

        var enRecepciones = await Recepciones(db, Filial()).CrearAsync(new CrearRecepcionRequest { EnvioId = envio.EnvioId });
        var r = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, envio.EnvioId, usuario: Filial());

        Assert.Equal(ErrorType.Conflict, enRecepciones.ErrorType);
        Assert.Equal(RecepcionFilialService.RecibirloDelChofer, enRecepciones.Error);
        Assert.True(r.IsSuccess, r.Error);
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static IUserContext Transportacion() =>
        FakeUserContext.ConRoles(UsuarioTransportacion, "Encargado Transportación", 30, "Encargado Transportación");

    private static RecepcionService Recepciones(SistemaEnviosDbContext db, IUserContext u) =>
        new(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
}
