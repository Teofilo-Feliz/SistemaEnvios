using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Notificaciones;

/// <summary>
/// El chequeo rápido de la campana: la marca cambia cuando llega algo al rol del usuario, no con
/// lo de otros roles, y no alterna entre avisos de un mismo lote (comparten fecha).
/// </summary>
public sealed class UltimaNotificacionTests
{
    private const string RolTransportacion = "Encargado Transportación";
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Transportacion_CambiaConLoSuyo_NoConLoDeOtros()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = Transportacion(db);
        Avisar(db, AvisosDeCustodia.DestinoTransportacion, Inicio);
        var antes = await MarcaAsync(db, u);
        Assert.NotNull(antes);

        Avisar(db, AvisosDeCustodia.DestinoTecnologia, Inicio.AddMinutes(1));
        Assert.Equal(antes, await MarcaAsync(db, u));

        Avisar(db, AvisosDeCustodia.DestinoTransportacion, Inicio.AddMinutes(2));
        Assert.NotEqual(antes, await MarcaAsync(db, u));
    }

    [Fact]
    public async Task Lote_ConLaMismaFecha_LaMarcaNoAlterna()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = Transportacion(db);
        for (var i = 0; i < 5; i++) Avisar(db, AvisosDeCustodia.DestinoTransportacion, Inicio);

        var primera = await MarcaAsync(db, u);
        for (var i = 0; i < 5; i++) Assert.Equal(primera, await MarcaAsync(db, u));
    }

    [Fact]
    public async Task Global_CambiaConCualquierRol()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var u = FakeUserContext.Global(Guid.NewGuid());
        Assert.Null(await MarcaAsync(db, u));

        Avisar(db, AvisosDeCustodia.DestinoTramite, Inicio);
        var antes = await MarcaAsync(db, u);
        Avisar(db, AvisosDeCustodia.DestinoTecnologia, Inicio);
        Assert.NotEqual(antes, await MarcaAsync(db, u));
    }

    [Fact]
    public async Task SinAvisos_MarcaNula()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        Assert.Null(await MarcaAsync(db, Transportacion(db)));
    }

    private static void Avisar(SistemaEnviosDbContext db, string rol, DateTime fecha)
    {
        db.Notificaciones.Add(new Notificacion
        {
            Tipo = "PRUEBA", Titulo = "Aviso", Mensaje = "Aviso de prueba", DestinatarioRol = rol, FechaCreacion = fecha
        });
        db.SaveChanges();
        db.ChangeTracker.Clear();
    }

    private static async Task<string?> MarcaAsync(SistemaEnviosDbContext db, IUserContext u) =>
        (await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u)).UltimaMiaAsync()).Marca;

    private static IUserContext Transportacion(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTransportacion))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTransportacion, Perfil = (byte)PerfilAlcance.Transportacion });
            db.SaveChanges();
        }
        return FakeUserContext.ConRoles(Guid.NewGuid(), RolTransportacion, 1, RolTransportacion);
    }
}
