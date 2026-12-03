using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Seguridad;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Trámite y Archivo ve su tramo y nada más: los envíos internos hacia Tecnología entre
/// RECIBIDO_TRANSPORTACION y ENTREGADO_TECNOLOGIA, de todas las filiales; y, como historial, los
/// que él mismo recogió. Su token puede traer filial, pero eso no le da trato de filial.
/// </summary>
public sealed class AlcancePerfilTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";

    [Fact]
    public async Task AlcanceTramite_VeEnviosEnRecibidoTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync();

        var alcance = Alcance(db);

        Assert.Equal([envio.EnvioId], await IdsAsync(db, alcance));
        Assert.True((await alcance.VerificarAsync(envio.EnvioId)).IsSuccess);
    }

    [Fact]
    public async Task AlcanceTramite_VeRecibidoTramiteYEntregadoTecnologia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var recogido = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        var entregado = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);

        Assert.Equal([recogido.EnvioId, entregado.EnvioId], (await IdsAsync(db, Alcance(db))).Order());
    }

    [Fact]
    public async Task AlcanceTramite_NoVeEnTransito()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var enTransito = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);

        var alcance = Alcance(db);
        var r = await alcance.VerificarAsync(enTransito.EnvioId);

        Assert.Empty(await IdsAsync(db, alcance));
        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("El envío no está en el tramo de Trámite y Archivo.", r.Error);
    }

    [Fact]
    public async Task AlcanceTramite_NoVePrivados()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, privado: true);
        await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia, privado: true);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, conTransporte: false);

        Assert.Empty(await IdsAsync(db, Alcance(db)));
    }

    [Fact]
    public async Task AlcanceTramite_EnvioHaciaFilial_FueraDeAlcance()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var haciaFilial = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, DireccionEnvioEnum.HaciaFilial);

        var alcance = Alcance(db);
        var r = await alcance.VerificarAsync(haciaFilial.EnvioId);

        Assert.Empty(await IdsAsync(db, alcance));
        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("El envío no está en el tramo de Trámite y Archivo.", r.Error);
    }

    [Fact]
    public async Task AlcanceTramite_VeSuHistorialAunqueYaEsteRecibido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var recibido = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);
        await TrasladoAsync(db, recibido, EscenarioCustodia.UsuarioTramite);

        var alcance = Alcance(db);

        Assert.Equal([recibido.EnvioId], await IdsAsync(db, alcance));
        Assert.True((await alcance.VerificarAsync(recibido.EnvioId)).IsSuccess);
    }

    [Fact]
    public async Task AlcanceTramite_NoVeHistorialDeOtroUsuario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var recibido = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);
        await TrasladoAsync(db, recibido, EscenarioCustodia.UsuarioOtroTramite);

        Assert.Empty(await IdsAsync(db, Alcance(db)));
    }

    [Fact]
    public async Task AlcanceTramite_InventarioVacio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await e.EnvioEnTransportacionAsync();
        await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);

        var equipos = await (await Alcance(db).FiltrarEquiposAsync(db.Equipos)).ToListAsync();

        Assert.Empty(equipos);
    }

    /// <summary>Aunque su token traiga una filial mapeada, Trámite no opera sobre ubicaciones.</summary>
    [Fact]
    public async Task AlcanceTramite_NoOperaSobreUbicaciones()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Alcance(db).VerificarUbicacionAsync(e.Filial.UbicacionId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task Perfil_RolTramite_DevuelveTramiteArchivo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var usuario = Usuario();

        var resultado = await new PerfilUsuarioService(db, usuario, Alcance(db, usuario),
            new VinculoChoferService(db, new UnitOfWork(db), usuario, TimeProvider.System, NullLogger<VinculoChoferService>.Instance)).ObtenerAsync();

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal("TramiteArchivo", resultado.Value!.Perfil);
        Assert.False(resultado.Value.PuedeFiltrarPorFilial);
    }

    [Fact]
    public async Task PoliticaTramiteTraslado_EstaRegistrada()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();

        var politica = await provider.GetRequiredService<IAuthorizationPolicyProvider>()
            .GetPolicyAsync(PermissionNames.TramiteTraslado);

        Assert.NotNull(politica);
    }

    private static FakeUserContext Usuario() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioTramite, "Auxiliar de Archivo", EscenarioCustodia.FilialExternaId, RolTramite);

    private static IAlcanceEnvios Alcance(SistemaEnviosDbContext db, IUserContext? usuario = null)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        return AlcanceDePrueba.Crear(db, usuario ?? Usuario());
    }

    private static async Task<List<int>> IdsAsync(SistemaEnviosDbContext db, IAlcanceEnvios alcance) =>
        await (await alcance.FiltrarAsync(db.Envios)).Select(x => x.EnvioId).ToListAsync();

    private static async Task TrasladoAsync(SistemaEnviosDbContext db, Envio envio, Guid usuarioId)
    {
        db.TrasladosTramite.Add(new TrasladoTramite
        {
            EnvioId = envio.EnvioId, UsuarioId = usuarioId, NombreUsuario = "Auxiliar",
            FechaRecogida = DateTime.UtcNow.AddHours(-2), FechaEntrega = DateTime.UtcNow.AddHours(-1), Activo = false
        });
        await db.SaveChangesAsync();
    }
}
