using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Casos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// El desplegable de equipos cuando Tecnología arma un envío hacia una filial.
///
/// La regla: aparece lo que está físicamente en Tecnología, libre y asignado a una filial
/// (<c>Equipo.UbicacionAsignadaId</c>), con el ticket de su caso abierto si lo tiene. Lo que no
/// tiene filial —quitado de ella o todavía sin asignar— se asigna por «Asignar a filial», y lo
/// descartado no sale nunca.
/// </summary>
public sealed class EquiposEnTecnologiaTests
{
    private static readonly Guid UsuarioId = Guid.Parse("8f69cd83-4ce7-46d8-a74f-f34ce7fd5ef2");

    /// <summary>Sin filtro, lo de todas las filiales: es lo que se ve antes de elegir destino.</summary>
    [Fact]
    public async Task SinFiltroTraeLoDeTodasLasFiliales()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(["TEC-AZUA", "TEC-SANTIAGO"], Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// Asignado a una filial y sin caso abierto (p. ej. tras la carga inicial): se ofrece, sin
    /// ticket, y el formulario pide uno nuevo.
    /// </summary>
    [Fact]
    public async Task ListarEnTecnologia_AsignadoSinCaso_ApareceSinTicket()
    {
        await using var db = await SembrarAsync();
        await AgregarEnTecnologiaAsync(db, "TEC-SIN-CASO", asignadaA: "Santiago");

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.True(resultado.IsSuccess, resultado.Error);
        var equipo = Assert.Single(resultado.Value!.Items, x => x.NumeroSerie == "TEC-SIN-CASO");
        Assert.Null(equipo.NumeroTicket);
        Assert.Equal(Ubicacion(db, "Santiago"), equipo.FilialId);
    }

    /// <summary>
    /// Sin filial asignada no es de nadie, aunque le quede un caso abierto: no sale ni con filtro
    /// ni sin él; se asigna por «Asignar a filial».
    /// </summary>
    [Fact]
    public async Task ListarEnTecnologia_SinFilial_NoAparece()
    {
        await using var db = await SembrarAsync();
        var huerfano = await AgregarEnTecnologiaAsync(db, "TEC-SIN-FILIAL", asignadaA: null);
        await AbrirCasoAsync(db, huerfano, Ubic(db, "Santiago"), Ubic(db, "Tecnología"),
            db.EstadosEnvio.First(), "321", cerrado: false);

        var todos = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());
        var deSantiago = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Santiago") });

        Assert.True(todos.IsSuccess, todos.Error);
        Assert.DoesNotContain("TEC-SIN-FILIAL", Seriales(todos.Value!.Items));
        Assert.DoesNotContain("TEC-LIBRE", Seriales(todos.Value!.Items));
        Assert.DoesNotContain("TEC-SIN-FILIAL", Seriales(deSantiago.Value!.Items));
    }

    /// <summary>Un equipo descartado no reaparece en el inventario de Tecnología.</summary>
    [Fact]
    public async Task ListarEnTecnologia_ExcluyeDadosDeBaja()
    {
        await using var db = await SembrarAsync();
        var baja = await AgregarEnTecnologiaAsync(db, "TEC-BAJA", asignadaA: "Santiago",
            estado: EstadoInventarioEquipoEnum.DadoDeBaja);
        await AbrirCasoAsync(db, baja, Ubic(db, "Santiago"), Ubic(db, "Tecnología"),
            db.EstadosEnvio.First(), "654", cerrado: false);

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.DoesNotContain("TEC-BAJA", Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// La filial dueña es la asignada, no la del caso: un equipo cuyo caso abrió Azua pero que
    /// hoy está asignado a Santiago sale con Santiago y no con Azua.
    /// </summary>
    [Fact]
    public async Task ListarEnTecnologia_FiltraPorFilialAsignada()
    {
        await using var db = await SembrarAsync();
        var equipo = await AgregarEnTecnologiaAsync(db, "TEC-ASIGNADO-SANTIAGO", asignadaA: "Santiago");
        await AbrirCasoAsync(db, equipo, Ubic(db, "Azua"), Ubic(db, "Tecnología"),
            db.EstadosEnvio.First(), "987", cerrado: false);

        var deSantiago = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Santiago") });
        var deAzua = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Azua") });

        Assert.True(deSantiago.IsSuccess, deSantiago.Error);
        var fila = Assert.Single(deSantiago.Value!.Items, x => x.NumeroSerie == "TEC-ASIGNADO-SANTIAGO");
        Assert.Equal(Ubicacion(db, "Santiago"), fila.FilialId);
        Assert.Equal("987", fila.NumeroTicket);
        Assert.DoesNotContain("TEC-ASIGNADO-SANTIAGO", Seriales(deAzua.Value!.Items));
    }

    /// <summary>Un equipo que está en su filial no lo puede mandar Tecnología.</summary>
    [Fact]
    public async Task NoTraeEquiposQueNoEstanEnTecnologia()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.DoesNotContain("SN-EN-SU-FILIAL", Seriales(resultado.Value!.Items));
    }

    [Fact]
    public async Task FiltrarPorFilialTraeSoloLosDeEsaFilial()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Santiago") });

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(["TEC-SANTIAGO"], Seriales(resultado.Value!.Items));
    }

    [Fact]
    public async Task FiltrarPorFilialDejaFueraLosDeOtra()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Santiago") });

        Assert.DoesNotContain("TEC-AZUA", Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// El ticket es lo que hace reconocible al equipo: dos máquinas del mismo modelo solo se
    /// distinguen por el serial, que nadie se sabe de memoria.
    /// </summary>
    [Fact]
    public async Task CadaEquipoConCasoTraeSuTicketYSuFilial()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());
        var equipo = resultado.Value!.Items.Single(x => x.NumeroSerie == "TEC-SANTIAGO");

        Assert.Equal("145", equipo.NumeroTicket);
        Assert.Equal(Ubicacion(db, "Santiago"), equipo.FilialId);
    }

    /// <summary>
    /// Quitarlo de la filial cierra el caso y deja el equipo sin filial: desaparece de este
    /// desplegable, y para mandarlo a otra hay que asignarlo por «Asignar a filial».
    /// </summary>
    [Fact]
    public async Task UnCasoCerradoSacaAlEquipoDeLaLista()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { FilialId = Ubicacion(db, "Santiago") });

        Assert.DoesNotContain("TEC-DESCARTADO", Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// La lista lleva los tickets de todas las filiales, así que no la ve una filial: sería el
    /// inventario completo de la sede en manos de quien solo debería ver lo suyo.
    /// </summary>
    [Fact]
    public async Task UnaFilialNoVeElInventarioDeLaSede()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db, "Asistente Administrativo")
            .ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
    }

    [Fact]
    public async Task BuscaPorNumeroDeTicket()
    {
        await using var db = await SembrarAsync();

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { Search = "145" });

        Assert.Equal(["TEC-SANTIAGO"], Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// Un equipo que ya va de vuelta a su filial con el chofer no está en Tecnología, aunque su
    /// ubicación en la base se mueva recién al recibirlo. Antes seguía saliendo en el desplegable
    /// y se podía intentar meterlo en otro envío mientras viajaba.
    /// </summary>
    [Theory]
    [InlineData(EstadoEnvioCodigos.EnTransportacion)]
    [InlineData(EstadoEnvioCodigos.EnTransito)]
    public async Task UnEquipoQueYaSalioEnOtroEnvioNoAparece(string codigoEstado)
    {
        await using var db = await SembrarAsync();
        await ReservarEnEnvioHaciaFilialAsync(db, "TEC-SANTIAGO", codigoEstado);

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.True(resultado.IsSuccess, resultado.Error);
        Assert.Equal(["TEC-AZUA"], Seriales(resultado.Value!.Items));
    }

    /// <summary>
    /// Mientras el envío se prepara el equipo sigue físicamente en Tecnología, pero ya va en ese
    /// envío: para armar otro no se ofrece (solo llevaba al rechazo al guardar).
    /// </summary>
    [Fact]
    public async Task UnEquipoEnUnEnvioQueAunSePreparaNoSeOfreceParaOtro()
    {
        await using var db = await SembrarAsync();
        await ReservarEnEnvioHaciaFilialAsync(db, "TEC-SANTIAGO", EstadoEnvioCodigos.EnPreparacionTecnologia);

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(new ConsultarEquiposEnTecnologiaRequest());

        Assert.Equal(["TEC-AZUA"], Seriales(resultado.Value!.Items));
    }

    /// <summary>La edición de ese mismo envío sí lo encuentra, para mostrar su marca y modelo.</summary>
    [Fact]
    public async Task AlEditarElEnvio_SusPropiosEquiposSiAparecen()
    {
        await using var db = await SembrarAsync();
        await ReservarEnEnvioHaciaFilialAsync(db, "TEC-SANTIAGO", EstadoEnvioCodigos.EnPreparacionTecnologia);
        var envioId = db.Envios.Single(x => x.NumeroEnvio == "ENV-VUELTA-TEC-SANTIAGO").EnvioId;

        var resultado = await Servicio(db).ListarEquiposEnTecnologiaAsync(
            new ConsultarEquiposEnTecnologiaRequest { ExceptoEnvioId = envioId });

        Assert.Equal(["TEC-AZUA", "TEC-SANTIAGO"], Seriales(resultado.Value!.Items));
    }

    private static async Task ReservarEnEnvioHaciaFilialAsync(SistemaEnviosDbContext db, string serie, string codigoEstado)
    {
        var equipo = db.Equipos.Single(x => x.NumeroSerie == serie);
        var estado = new EstadoEnvio { Codigo = codigoEstado, Nombre = codigoEstado, Activo = true };
        db.EstadosEnvio.Add(estado);
        await db.SaveChangesAsync();

        var envio = new Envio
        {
            NumeroEnvio = $"ENV-VUELTA-{serie}",
            UbicacionOrigenId = Ubicacion(db, "Tecnología"),
            UbicacionDestinoId = Ubicacion(db, "Santiago"),
            EstadoEnvioId = estado.EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaFilial,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
        {
            EquipoId = equipo.EquipoId,
            EnvioId = envio.EnvioId,
            FechaReserva = DateTime.UtcNow,
            UsuarioId = UsuarioId
        });
        await db.SaveChangesAsync();
    }

    private static Ubicacion Ubic(SistemaEnviosDbContext db, string nombre) =>
        db.Ubicaciones.First(x => x.Nombre == nombre);

    private static async Task<Equipo> AgregarEnTecnologiaAsync(
        SistemaEnviosDbContext db, string serie, string? asignadaA,
        EstadoInventarioEquipoEnum estado = EstadoInventarioEquipoEnum.Activo)
    {
        var equipo = new Equipo
        {
            TipoEquipoId = db.TiposEquipo.First().TipoEquipoId,
            UbicacionActualId = Ubicacion(db, "Tecnología"),
            UbicacionAsignadaId = asignadaA is null ? null : Ubicacion(db, asignadaA),
            EstadoInventario = estado,
            Marca = "Dell",
            Modelo = "LX",
            NumeroSerie = serie
        };
        db.Equipos.Add(equipo);
        await db.SaveChangesAsync();
        return equipo;
    }

    private static string[] Seriales(IEnumerable<EquipoEnTecnologiaResponse> items) =>
        [.. items.Select(x => x.NumeroSerie ?? string.Empty).Order()];

    private static int Ubicacion(SistemaEnviosDbContext db, string nombre) =>
        db.Ubicaciones.First(x => x.Nombre == nombre).UbicacionId;

    private static CasoEquipoService Servicio(SistemaEnviosDbContext db, string rol = "Programador Senior")
    {
        IUserContext u = new FakeUserContext(UsuarioId, "1,AZUA", roles: [rol]);
        return new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "F41", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        var estado = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        db.AddRange(santiago, azua, tecnologia, tipo, estado);
        db.AddRange(
            new PerfilPosicion { Posicion = "Programador Senior", Perfil = (byte)PerfilAlcance.Global },
            new PerfilPosicion { Posicion = "Asistente Administrativo", Perfil = (byte)PerfilAlcance.Filial });
        await db.SaveChangesAsync();

        var deSantiago = EnTecnologia("TEC-SANTIAGO", "L1", santiago);
        var deAzua = EnTecnologia("TEC-AZUA", "L2", azua);
        var libre = EnTecnologia("TEC-LIBRE", "L3", null);
        // Quitado de su filial: sin filial y con el caso cerrado.
        var descartado = EnTecnologia("TEC-DESCARTADO", "L4", null);
        var enSuFilial = new Equipo
        {
            TipoEquipoId = tipo.TipoEquipoId,
            UbicacionActualId = santiago.UbicacionId,
            UbicacionAsignadaId = santiago.UbicacionId,
            Marca = "Dell",
            Modelo = "L5",
            NumeroSerie = "SN-EN-SU-FILIAL"
        };
        db.Equipos.AddRange(deSantiago, deAzua, libre, descartado, enSuFilial);
        await db.SaveChangesAsync();

        await AbrirCasoAsync(db, deSantiago, santiago, tecnologia, estado, "145", cerrado: false);
        await AbrirCasoAsync(db, deAzua, azua, tecnologia, estado, "900", cerrado: false);
        await AbrirCasoAsync(db, descartado, santiago, tecnologia, estado, "700", cerrado: true);
        return db;

        Equipo EnTecnologia(string serie, string modelo, Ubicacion? asignada) => new()
        {
            TipoEquipoId = tipo.TipoEquipoId,
            UbicacionActualId = tecnologia.UbicacionId,
            UbicacionAsignadaId = asignada?.UbicacionId,
            Marca = "Dell",
            Modelo = modelo,
            NumeroSerie = serie
        };
    }

    private static async Task AbrirCasoAsync(
        SistemaEnviosDbContext db, Equipo equipo, Ubicacion filial, Ubicacion tecnologia,
        EstadoEnvio estado, string ticket, bool cerrado)
    {
        var envio = new Envio
        {
            NumeroEnvio = $"ENV-{ticket}",
            UbicacionOrigenId = filial.UbicacionId,
            UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId,
            Direccion = DireccionEnvioEnum.HaciaTecnologia,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();

        db.EnvioEquipos.Add(new EnvioEquipo
        {
            EnvioId = envio.EnvioId,
            EquipoId = equipo.EquipoId,
            NumeroTicket = ticket,
            UsuarioSolicitanteId = UsuarioId,
            Observaciones = "Apertura",
            FechaCierreCaso = cerrado ? DateTime.UtcNow : null,
            MotivoCierreCaso = cerrado ? "Descartado de la filial: prueba" : null
        });
        await db.SaveChangesAsync();
    }
}
