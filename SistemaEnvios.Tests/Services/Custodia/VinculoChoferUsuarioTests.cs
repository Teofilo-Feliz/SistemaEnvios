using Microsoft.Extensions.Logging.Abstractions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Nadie elige a mano el usuario de un chofer: crear, editar y habilitar al chofer re-evalúan el
/// vínculo por código de empleado, y el resultado dice con quién quedó vinculado.
/// </summary>
public sealed class VinculoChoferUsuarioTests
{
    private static readonly Guid Admin = Guid.Parse("adadadad-0000-4000-8000-000000000001");

    [Fact]
    public async Task Crear_UsuarioYaEntro_QuedaVinculadoYLoDice()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var usuario = await UsuarioChoferAsync(db, "Wilkin Rosario", codigo: "3007", correo: "wrosario@adr.com");

        var r = await Servicio(db).CrearChoferAsync(new GuardarChoferInternoRequest { NombreCompleto = "Wilkin Rosario Núñez", NumeroEmpleado = " 3007 " });

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Vinculado);
        Assert.Equal("Wilkin Rosario", r.Value.NombreUsuario);
        Assert.Equal("wrosario@adr.com", r.Value.CorreoUsuario);
        Assert.Equal(usuario.UsuarioExternoId, (await db.ChoferesInternos.FindAsync(r.Value.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Crear_NadieConEseCodigo_QuedaEsperando()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).CrearChoferAsync(new GuardarChoferInternoRequest { NombreCompleto = "Wilkin Rosario Núñez", NumeroEmpleado = "3007" });

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Vinculado);
        Assert.Null(r.Value.NombreUsuario);
        Assert.Null(r.Value.CorreoUsuario);
        Assert.Null((await db.ChoferesInternos.FindAsync(r.Value.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Editar_CorrigeCodigo_DesvinculaYVinculaAlCorrecto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await UsuarioChoferAsync(db, "Ramón (otro)", EscenarioCustodia.UsuarioChofer, codigo: "EMP-4101");
        var correcto = await UsuarioChoferAsync(db, "Ramón Castillo", codigo: "3007", correo: "rcastillo@adr.com");

        var r = await Servicio(db).ActualizarChoferAsync(Editar(e.Chofer, codigo: "3007"));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal((true, "Ramón Castillo", "rcastillo@adr.com"), (r.Value!.Vinculado, r.Value.NombreUsuario, r.Value.CorreoUsuario));
        Assert.Equal(correcto.UsuarioExternoId, (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Editar_MismoCodigoVinculoViejoEquivocado_LoCorrige()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await UsuarioChoferAsync(db, "Vinculado a mano", EscenarioCustodia.UsuarioChofer);
        var correcto = await UsuarioChoferAsync(db, "Ramón Castillo", codigo: "EMP-4101");

        var r = await Servicio(db).ActualizarChoferAsync(Editar(e.Chofer));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(correcto.UsuarioExternoId, (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Editar_SoloNombre_MismoUsuario_NoCambiaNada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await UsuarioChoferAsync(db, "Ramón Castillo", EscenarioCustodia.UsuarioChofer, codigo: "EMP-4101", correo: "rcastillo@adr.com");

        var r = await Servicio(db).ActualizarChoferAsync(Editar(e.Chofer, nombre: "Ramón Castillo Peña"));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal((true, "Ramón Castillo", "rcastillo@adr.com"), (r.Value!.Vinculado, r.Value.NombreUsuario, r.Value.CorreoUsuario));
        var chofer = (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!;
        Assert.Equal((EscenarioCustodia.UsuarioChofer, "Ramón Castillo Peña"), (chofer.UsuarioId!.Value, chofer.NombreCompleto));
    }

    /// <summary>
    /// Mientras el chofer tiene envíos a su cargo, cambiar su usuario le daría a otra persona el
    /// poder de entregar por él.
    /// </summary>
    [Fact]
    public async Task Editar_CambiariaUsuarioConEnviosACargo_Conflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(SistemaEnvios.Domain.Constants.EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        await UsuarioChoferAsync(db, "Otra persona", codigo: "EMP-4101");

        var r = await Servicio(db).ActualizarChoferAsync(Editar(e.Chofer));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ramón Castillo tiene envíos a su cargo. Para cambiar su código o su usuario, primero deben entregarse o pasarse a otro chofer.", r.Error);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Editar_ConEnviosACargo_MismoUsuario_SePuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(SistemaEnvios.Domain.Constants.EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        await UsuarioChoferAsync(db, "Ramón Castillo", EscenarioCustodia.UsuarioChofer, codigo: "EMP-4101");

        var r = await Servicio(db).ActualizarChoferAsync(Editar(e.Chofer, nombre: "Ramón Castillo Peña"));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EscenarioCustodia.UsuarioChofer, (await db.ChoferesInternos.FindAsync(e.Chofer.ChoferInternoId))!.UsuarioId);
    }

    [Fact]
    public async Task Habilitar_VinculaSiHayCandidato()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var chofer = await ChoferSinUsuarioAsync(db, activo: false);
        var usuario = await UsuarioChoferAsync(db, "Wilkin Rosario", codigo: "EMP-4103");

        var r = await Servicio(db).CambiarChoferActivoAsync(chofer.ChoferInternoId, true);

        Assert.True(r.IsSuccess, r.Error);
        var guardado = (await db.ChoferesInternos.FindAsync(chofer.ChoferInternoId))!;
        Assert.Equal((true, usuario.UsuarioExternoId), (guardado.Activo, guardado.UsuarioId!.Value));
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

    internal static CatalogoTransporteService Servicio(SistemaEnviosDbContext db)
    {
        var usuario = FakeUserContext.Global(Admin);
        return new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario),
            new VinculoChoferService(db, new UnitOfWork(db), usuario, TimeProvider.System, NullLogger<VinculoChoferService>.Instance));
    }

    private static GuardarChoferInternoRequest Editar(ChoferInterno chofer, string? nombre = null, string? codigo = null) => new()
    {
        ChoferInternoId = chofer.ChoferInternoId,
        NombreCompleto = nombre ?? chofer.NombreCompleto,
        NumeroEmpleado = codigo ?? chofer.NumeroEmpleado
    };

    private static async Task<UsuarioReferencia> UsuarioChoferAsync(
        SistemaEnviosDbContext db, string nombre, Guid? id = null, string? codigo = null, string? correo = null)
    {
        var u = new UsuarioReferencia
        {
            UsuarioExternoId = id ?? Guid.NewGuid(), NombreCompleto = nombre, EsChofer = true, Activo = true,
            NumeroEmpleado = codigo, Correo = correo, FechaUltimaSincronizacion = DateTime.UtcNow
        };
        db.UsuariosReferencia.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    private static async Task<ChoferInterno> ChoferSinUsuarioAsync(SistemaEnviosDbContext db, bool activo = true)
    {
        var c = new ChoferInterno { NombreCompleto = "Wilkin Rosario Núñez", NumeroEmpleado = "EMP-4103", Activo = activo };
        db.ChoferesInternos.Add(c);
        await db.SaveChangesAsync();
        return c;
    }
}
