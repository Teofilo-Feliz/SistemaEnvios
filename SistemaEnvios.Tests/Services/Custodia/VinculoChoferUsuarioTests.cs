using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// El chofer entra una vez, queda registrado como usuario chofer, y el administrador de la flota
/// lo elige de una lista para vincularlo a su ChoferInterno. Un usuario es un solo chofer.
/// </summary>
public sealed class VinculoChoferUsuarioTests
{
    private static readonly Guid Admin = Guid.Parse("adadadad-0000-4000-8000-000000000001");

    [Fact]
    public async Task Vincular_UsuarioLibre_QuedaVinculado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var nuevo = await UsuarioChoferAsync(db, "Wilkin Rosario");
        var sinUsuario = await ChoferSinUsuarioAsync(db);

        var r = await Servicio(db).VincularUsuarioAsync(sinUsuario.ChoferInternoId, nuevo.UsuarioExternoId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(nuevo.UsuarioExternoId, (await db.ChoferesInternos.FindAsync(sinUsuario.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Vincular_UsuarioDeOtroChofer_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await UsuarioChoferAsync(db, "Ramón Castillo", EscenarioCustodia.UsuarioChofer);
        var sinUsuario = await ChoferSinUsuarioAsync(db);

        var r = await Servicio(db).VincularUsuarioAsync(sinUsuario.ChoferInternoId, EscenarioCustodia.UsuarioChofer);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ese usuario ya está vinculado al chofer Ramón Castillo.", r.Error);
    }

    [Fact]
    public async Task Vincular_Null_Desvincula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).VincularUsuarioAsync(e.Chofer.ChoferInternoId, null);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Null((await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Vincular_UsuarioQueNoEsChofer_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var sinUsuario = await ChoferSinUsuarioAsync(db);

        var r = await Servicio(db).VincularUsuarioAsync(sinUsuario.ChoferInternoId, Guid.NewGuid());

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task Disponibles_ExcluyeVinculadosYNoChoferes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var libre = await UsuarioChoferAsync(db, "Wilkin Rosario");
        await UsuarioChoferAsync(db, "Ya vinculado", EscenarioCustodia.UsuarioChofer);
        db.UsuariosReferencia.Add(new UsuarioReferencia
        {
            UsuarioExternoId = Guid.NewGuid(), NombreCompleto = "Técnico", EsTecnico = true, Activo = true,
            FechaUltimaSincronizacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var r = await Servicio(db).ListarUsuariosChoferDisponiblesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([libre.UsuarioExternoId], r.Value!.Select(x => x.UsuarioId));
    }

    [Fact]
    public async Task ListarChoferes_MuestraElUsuarioVinculado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        await UsuarioChoferAsync(db, "Ramón Castillo (AuthManager)", EscenarioCustodia.UsuarioChofer);

        var r = await Servicio(db).ListarChoferesAsync(new ConsultarCatalogoRequest());

        var ramon = r.Value!.Items.Single(x => x.NumeroEmpleado == "EMP-4101");
        Assert.Equal(EscenarioCustodia.UsuarioChofer, ramon.UsuarioId);
        Assert.Equal("Ramón Castillo (AuthManager)", ramon.NombreUsuario);
    }

    /// <summary>
    /// Mientras el chofer tiene envíos a su cargo, cambiar o quitar su usuario le daría a otra
    /// persona el poder de entregar por él (o dejaría el envío sin nadie que pueda entregarlo).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CambiarUsuario_ConEnviosACargo_Conflicto(bool desvincular)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(SistemaEnvios.Domain.Constants.EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        var otro = await UsuarioChoferAsync(db, "Wilkin Rosario");

        var r = await Servicio(db).VincularUsuarioAsync(e.Chofer.ChoferInternoId, desvincular ? null : otro.UsuarioExternoId);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    /// <summary>Desactivar a quien tiene envíos los deja varados: nadie podría entregarlos.</summary>
    [Fact]
    public async Task Desactivar_ConEnviosACargo_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(SistemaEnvios.Domain.Constants.EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);

        var r = await Servicio(db).CambiarChoferActivoAsync(e.Chofer.ChoferInternoId, false);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.True((await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.Activo);
    }

    [Fact]
    public async Task Desactivar_SinEnviosACargo_SePuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).CambiarChoferActivoAsync(e.Chofer.ChoferInternoId, false);

        Assert.True(r.IsSuccess, r.Error);
    }

    private static CatalogoTransporteService Servicio(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), FakeUserContext.Global(Admin), AlcanceDePrueba.Crear(db, FakeUserContext.Global(Admin)));

    private static async Task<UsuarioReferencia> UsuarioChoferAsync(SistemaEnviosDbContext db, string nombre, Guid? id = null)
    {
        var u = new UsuarioReferencia
        {
            UsuarioExternoId = id ?? Guid.NewGuid(), NombreCompleto = nombre, EsChofer = true, Activo = true,
            FechaUltimaSincronizacion = DateTime.UtcNow
        };
        db.UsuariosReferencia.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    private static async Task<ChoferInterno> ChoferSinUsuarioAsync(SistemaEnviosDbContext db)
    {
        var c = new ChoferInterno { NombreCompleto = "Wilkin Rosario Núñez", NumeroEmpleado = "EMP-4103", Activo = true };
        db.ChoferesInternos.Add(c);
        await db.SaveChangesAsync();
        return c;
    }
}
