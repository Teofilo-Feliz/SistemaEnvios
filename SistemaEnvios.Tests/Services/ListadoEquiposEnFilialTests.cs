using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// La lista de equipos de una filial es lo que hay físicamente en ella. Un equipo que la filial
/// mandó a Tecnología, o que ya va con el chofer, no está ahí aunque haya pasado por ella o su
/// ubicación todavía no se haya movido (se mueve al recibirlo en el destino).
/// Ver la ficha es otra cosa: la filial sigue pudiendo abrir esos equipos desde sus envíos.
/// </summary>
public sealed class ListadoEquiposEnFilialTests
{
    private static readonly Guid UsuarioId = Guid.Parse("5b0f3c7e-9d21-4a8e-b6f4-2c71e0d9a813");
    private const string PosicionFilial = "Administrador de Filial";
    private const string PosicionGlobal = "Programador Senior";

    [Fact]
    public async Task Filial_NoListaLoQueMandoATecnologia()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesAsync(db, PosicionFilial, new ConsultarEquiposRequest());

        Assert.DoesNotContain("SN-ENVIADO", series);
        Assert.DoesNotContain("SN-VIENE", series);
    }

    [Fact]
    public async Task Filial_NoListaLoQueYaVaConElChofer()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesAsync(db, PosicionFilial, new ConsultarEquiposRequest());

        Assert.DoesNotContain("SN-CON-CHOFER", series);
    }

    [Fact]
    public async Task Filial_SiListaLoQueSigueEnElLocal()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesAsync(db, PosicionFilial, new ConsultarEquiposRequest());

        // Libre y en un envío que aún no sale. El entregado al chofer ya no está en el local,
        // aunque él todavía no haya confirmado: lo tiene en la mano (EquiposAunEnOrigen).
        Assert.Equal(["SN-EN-ENVIO", "SN-LIBRE"], series.Order());
    }

    [Fact]
    public async Task ParaUnEnvio_NoOfreceLoQueYaVaEnOtroEnvioActivo()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesAsync(db, PosicionFilial, new ConsultarEquiposRequest { SoloDisponibles = true });

        // Siguen en el local, pero ya están en un envío: elegirlos solo llevaba al rechazo al guardar.
        Assert.Equal(["SN-LIBRE"], series);
    }

    [Fact]
    public async Task ParaEditarUnEnvio_OfreceTambienLosDeEseMismoEnvio()
    {
        await using var db = await SembrarAsync();
        var envioId = await db.ReservasEquipoEnvio
            .Where(r => r.Equipo.NumeroSerie == "SN-EN-ENVIO").Select(r => r.EnvioId).SingleAsync();

        var series = await SeriesAsync(db, PosicionFilial,
            new ConsultarEquiposRequest { SoloDisponibles = true, ExceptoEnvioId = envioId });

        Assert.Equal(["SN-EN-ENVIO", "SN-LIBRE"], series.Order());
    }

    [Fact]
    public async Task Filial_SigueAbriendoLaFichaDeLoQueMando()
    {
        await using var db = await SembrarAsync();
        var enviado = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-ENVIADO");

        var ficha = await Servicio(db, PosicionFilial).ObtenerAsync(enviado.EquipoId);

        Assert.True(ficha.IsSuccess, ficha.Error);
    }

    [Fact]
    public async Task FiltroPorUbicacion_NoTraeLoQueYaSalioDeAhi()
    {
        await using var db = await SembrarAsync();
        var sde = await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == 31);

        var series = await SeriesAsync(db, PosicionGlobal, new ConsultarEquiposRequest { UbicacionActualId = sde.UbicacionId });

        Assert.DoesNotContain("SN-CON-CHOFER", series);
        Assert.Contains("SN-LIBRE", series);
    }

    [Fact]
    public async Task Global_SinFiltro_ListaTodoElInventario()
    {
        await using var db = await SembrarAsync();

        var series = await SeriesAsync(db, PosicionGlobal, new ConsultarEquiposRequest());

        Assert.Equal(6, series.Count);
    }

    private static async Task<List<string>> SeriesAsync(SistemaEnviosDbContext db, string posicion, ConsultarEquiposRequest request)
    {
        var r = await Servicio(db, posicion).ListarAsync(request);
        Assert.True(r.IsSuccess, r.Error);
        return [.. r.Value!.Items.Select(x => x.NumeroSerie!)];
    }

    private static EquipoService Servicio(SistemaEnviosDbContext db, string posicion)
    {
        IUserContext u = new FakeUserContext(UsuarioId, "31,SANTO DOMINGO ESTE", roles: [posicion]);
        return new EquipoService(
            db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(),
            u, AlcanceDePrueba.Crear(db, u));
    }

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var sde = new Ubicacion { Nombre = "Santo Domingo Este", CodigoCentro = "SDE", FilialExternaId = 31, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(sde, tecnologia, tipo);
        db.AddRange(
            new PerfilPosicion { Posicion = PosicionFilial, Perfil = (byte)PerfilAlcance.Filial },
            new PerfilPosicion { Posicion = PosicionGlobal, Perfil = (byte)PerfilAlcance.Global });
        var estados = new[]
        {
            EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EntregadoAChofer,
            EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoPorTecnologia
        }.ToDictionary(x => x, x => new EstadoEnvio { Codigo = x, Nombre = x, Activo = true });
        db.EstadosEnvio.AddRange(estados.Values);
        await db.SaveChangesAsync();

        Equipo Nuevo(string serie, Ubicacion donde) => new()
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = donde.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = serie,
            // Todos son de Santo Domingo Este: los que están en Tecnología, porque la filial los mandó o porque van hacia ella.
            UbicacionAsignadaId = sde.UbicacionId
        };

        var libre = Nuevo("SN-LIBRE", sde);
        var enEnvio = Nuevo("SN-EN-ENVIO", sde);
        var esperando = Nuevo("SN-ESPERANDO-CHOFER", sde);
        var conChofer = Nuevo("SN-CON-CHOFER", sde);
        var enviado = Nuevo("SN-ENVIADO", tecnologia);
        var viene = Nuevo("SN-VIENE", tecnologia);
        db.Equipos.AddRange(libre, enEnvio, esperando, conChofer, enviado, viene);
        await db.SaveChangesAsync();

        // Ida: los que salen de la filial, cada uno en un estado.
        await EnvioAsync(db, sde, tecnologia, estados[EstadoEnvioCodigos.EnFilial], enEnvio, reservado: true);
        await EnvioAsync(db, sde, tecnologia, estados[EstadoEnvioCodigos.EntregadoAChofer], esperando, reservado: true);
        await EnvioAsync(db, sde, tecnologia, estados[EstadoEnvioCodigos.EnTransito], conChofer, reservado: true);
        // Ya recibido en Tecnología: la reserva se liberó y la ubicación se movió.
        await EnvioAsync(db, sde, tecnologia, estados[EstadoEnvioCodigos.RecibidoPorTecnologia], enviado, reservado: false);
        // Vuelta: le viene a la filial, pero todavía no llega.
        await EnvioAsync(db, tecnologia, sde, estados[EstadoEnvioCodigos.EnTransito], viene, reservado: true);
        return db;
    }

    private static async Task EnvioAsync(
        SistemaEnviosDbContext db, Ubicacion origen, Ubicacion destino, EstadoEnvio estado, Equipo equipo, bool reservado)
    {
        var envio = new Envio
        {
            NumeroEnvio = $"ENV-{equipo.NumeroSerie}",
            UbicacionOrigenId = origen.UbicacionId,
            UbicacionDestinoId = destino.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId,
            Direccion = origen.Tipo == TipoUbicacionEnum.Filial ? DireccionEnvioEnum.HaciaTecnologia : DireccionEnvioEnum.HaciaFilial,
            UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        db.EnvioEquipos.Add(new EnvioEquipo
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "1",
            UsuarioSolicitanteId = UsuarioId, Observaciones = "x"
        });
        if (reservado)
            db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
            { EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId });
        await db.SaveChangesAsync();
    }
}
