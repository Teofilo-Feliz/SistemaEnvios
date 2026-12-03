using SistemaEnvios.Application.DTOs.Transportes;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Transportes;

/// <summary>
/// La tarjeta de cada chofer en Transportación dice si ya está vinculado a su usuario, si espera
/// su primer inicio de sesión, si hay un conflicto que se arregla con Editar o si está inactivo.
/// El estado se calcula al listar; no se guarda.
/// </summary>
public sealed class GestionChoferesTests
{
    [Fact]
    public async Task Vinculado_MuestraCorreoYPosicionDelUsuario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = await UsuarioAsync(db, "Wilkin Rosario", "3007", correo: "wrosario@adr.com", posicion: "Chofer II");
        await ChoferAsync(db, "Wilkin Rosario Núñez", "3007", usuarioId: u.UsuarioExternoId);

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal(EstadoVinculoChofer.Vinculado, x.Estado);
        Assert.Null(x.MotivoConflicto);
        Assert.Equal(("Wilkin Rosario", "wrosario@adr.com", "Chofer II"), (x.NombreUsuario, x.CorreoUsuario, x.PosicionUsuario));
    }

    [Fact]
    public async Task Esperando_SinUsuarioConEseCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await ChoferAsync(db, "Wilkin Rosario Núñez", "3007");

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal(EstadoVinculoChofer.Esperando, x.Estado);
        Assert.Null(x.MotivoConflicto);
        Assert.Null(x.NombreUsuario);
    }

    [Fact]
    public async Task Inactivo_AunqueTengaConflicto()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = await UsuarioAsync(db, "Wilkin Rosario", "9999");
        await ChoferAsync(db, "Wilkin Rosario Núñez", "3007", activo: false, usuarioId: u.UsuarioExternoId);

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal(EstadoVinculoChofer.Inactivo, x.Estado);
        Assert.Null(x.MotivoConflicto);
    }

    [Fact]
    public async Task ConflictoA_EntroOtroConEsteCodigo_PeroVinculadoAOtroUsuario()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var aMano = await UsuarioAsync(db, "Vinculado a mano", codigo: null);
        await UsuarioAsync(db, "Ramón Castillo", "3007");
        await ChoferAsync(db, "Ramón Castillo Peña", "3007", usuarioId: aMano.UsuarioExternoId);

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal(EstadoVinculoChofer.Conflicto, x.Estado);
        Assert.Equal("Entró Ramón Castillo con este código, pero el chofer está vinculado a otro usuario. Guarda con Editar para corregirlo.", x.MotivoConflicto);
        Assert.Equal("Vinculado a mano", x.NombreUsuario);
    }

    [Fact]
    public async Task ConflictoB_UsuarioDelCodigoYaVinculadoAOtroChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = await UsuarioAsync(db, "Ramón Castillo", "3007");
        await ChoferAsync(db, "José Encarnación", "4102", usuarioId: u.UsuarioExternoId);
        var sinUsuario = await ChoferAsync(db, "Ramón Castillo Peña", "3007");

        var x = Assert.Single(await ListarAsync(db), c => c.ChoferInternoId == sinUsuario.ChoferInternoId);

        Assert.Equal(EstadoVinculoChofer.Conflicto, x.Estado);
        Assert.Equal("Ramón Castillo ya está vinculado al chofer José Encarnación. Revisa el código.", x.MotivoConflicto);
        Assert.Null(x.NombreUsuario);
    }

    [Fact]
    public async Task ConflictoC_CodigoDelUsuarioNoCoincide()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = await UsuarioAsync(db, "Ramón Castillo", "EMP-9");
        await ChoferAsync(db, "Ramón Castillo Peña", "3007", usuarioId: u.UsuarioExternoId);

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal(EstadoVinculoChofer.Conflicto, x.Estado);
        Assert.Equal("El código de su usuario (EMP-9) no coincide con el del chofer. Corrige el código y guarda.", x.MotivoConflicto);
    }

    [Fact]
    public async Task ConflictoC_GanaSobreA()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var aMano = await UsuarioAsync(db, "Vinculado a mano", "EMP-9");
        await UsuarioAsync(db, "Ramón Castillo", "3007");
        await ChoferAsync(db, "Ramón Castillo Peña", "3007", usuarioId: aMano.UsuarioExternoId);

        var x = Assert.Single(await ListarAsync(db));

        Assert.Equal("El código de su usuario (EMP-9) no coincide con el del chofer. Corrige el código y guarda.", x.MotivoConflicto);
    }

    [Fact]
    public async Task Conteos_IgnoranFiltroDeEstado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await SembrarUnoDeCadaAsync(db);

        var r = await VinculoChoferUsuarioTests.Servicio(db)
            .ListarGestionChoferesAsync(new ConsultarGestionChoferesRequest { Estado = EstadoVinculoChofer.Esperando });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new ConteoEstadosChoferResponse(4, 1, 1, 1, 1), r.Value!.Conteos);
        var x = Assert.Single(r.Value.Pagina.Items);
        Assert.Equal(EstadoVinculoChofer.Esperando, x.Estado);
        Assert.Equal(1, r.Value.Pagina.TotalItems);
    }

    [Fact]
    public async Task Search_PorNombreOCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await SembrarUnoDeCadaAsync(db);

        var porNombre = await ListarAsync(db, search: "Esperanza");
        var porCodigo = await ListarAsync(db, search: "3003");
        var conteo = (await VinculoChoferUsuarioTests.Servicio(db)
            .ListarGestionChoferesAsync(new ConsultarGestionChoferesRequest { Search = "Esperanza" })).Value!.Conteos;

        Assert.Equal("Esperanza Peña", Assert.Single(porNombre).NombreCompleto);
        Assert.Equal("E-3003", Assert.Single(porCodigo).NumeroEmpleado);
        Assert.Equal(new ConteoEstadosChoferResponse(1, 0, 1, 0, 0), conteo);
    }

    [Fact]
    public async Task Orden_ConflictosPrimero()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await SembrarUnoDeCadaAsync(db);
        await ChoferAsync(db, "Alberto Esperando", "E-3005");

        var r = await ListarAsync(db);

        Assert.Equal(
            ["Conflicto Ruiz", "Alberto Esperando", "Esperanza Peña", "Vinicio Lora", "Inés Inactiva"],
            r.Select(x => x.NombreCompleto).ToArray());
    }

    [Fact]
    public async Task Pagina_EnMemoria()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await SembrarUnoDeCadaAsync(db);

        var r = (await VinculoChoferUsuarioTests.Servicio(db)
            .ListarGestionChoferesAsync(new ConsultarGestionChoferesRequest { Page = 2, PageSize = 3 })).Value!.Pagina;

        Assert.Equal((2, 3, 4, 2), (r.Page, r.PageSize, r.TotalItems, r.TotalPages));
        Assert.Equal("Inés Inactiva", Assert.Single(r.Items).NombreCompleto);
    }

    private static async Task SembrarUnoDeCadaAsync(SistemaEnviosDbContext db)
    {
        var v = await UsuarioAsync(db, "Vinicio", "E-3001");
        await ChoferAsync(db, "Vinicio Lora", "E-3001", usuarioId: v.UsuarioExternoId);
        var c = await UsuarioAsync(db, "Conflicto", "E-9999");
        await ChoferAsync(db, "Conflicto Ruiz", "E-3002", usuarioId: c.UsuarioExternoId);
        await ChoferAsync(db, "Esperanza Peña", "E-3003");
        await ChoferAsync(db, "Inés Inactiva", "E-3004", activo: false);
    }

    private static async Task<IReadOnlyCollection<ChoferGestionResponse>> ListarAsync(SistemaEnviosDbContext db, string? search = null)
    {
        var r = await VinculoChoferUsuarioTests.Servicio(db)
            .ListarGestionChoferesAsync(new ConsultarGestionChoferesRequest { Search = search, PageSize = 100 });
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!.Pagina.Items;
    }

    private static async Task<UsuarioReferencia> UsuarioAsync(
        SistemaEnviosDbContext db, string nombre, string? codigo, string? correo = null, string? posicion = null)
    {
        var u = new UsuarioReferencia
        {
            UsuarioExternoId = Guid.NewGuid(), NombreCompleto = nombre, NumeroEmpleado = codigo, Correo = correo,
            Posicion = posicion, EsChofer = true, Activo = true, FechaUltimaSincronizacion = DateTime.UtcNow
        };
        db.UsuariosReferencia.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    private static async Task<ChoferInterno> ChoferAsync(
        SistemaEnviosDbContext db, string nombre, string codigo, bool activo = true, Guid? usuarioId = null)
    {
        var c = new ChoferInterno
        {
            NombreCompleto = nombre, NumeroEmpleado = codigo, Activo = activo, UsuarioId = usuarioId,
            FechaCreacion = DateTime.UtcNow, UsuarioCreacionId = Guid.NewGuid()
        };
        db.ChoferesInternos.Add(c);
        await db.SaveChangesAsync();
        return c;
    }
}
