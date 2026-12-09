using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Notificaciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// "Despachar" de Tecnología avisa al momento a Transportación que el envío espera chofer, y el
/// aviso se cierra solo cuando el envío sale de EN_TRANSPORTACION.
/// </summary>
public sealed class PorAsignarChoferTests
{
    private const string RolTransportacion = "Encargado Transportación";

    [Fact]
    public async Task Despachar_AvisaATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnPreparacionTecnologia, DireccionEnvioEnum.HaciaFilial);

        await DespacharAsync(db, envio);

        var aviso = await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer);
        Assert.Equal("TRANSPORTACION_POR_ASIGNAR", aviso.Tipo);
        Assert.Equal((AvisosDeCustodia.DestinoTransportacion, (int?)envio.EnvioId), (aviso.DestinatarioRol, aviso.EnvioId));
        Assert.Equal("Envío por asignar chofer", aviso.Titulo);
        Assert.Equal($"Tecnología entregó el envío {envio.NumeroEnvio} a Transportación, que debe asignarle un chofer para llevarlo a la filial.",
            aviso.Mensaje);
        Assert.True(Assert.Single((await Campana(db, Transportacion(db))).Items,
            x => x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer).Pendiente);
    }

    [Fact]
    public async Task PorAsignar_SeCierraAlSalirDeTransportacion_YNoRevive()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnPreparacionTecnologia, DireccionEnvioEnum.HaciaFilial);
        await DespacharAsync(db, envio);
        var avisadoEn = (await db.Notificaciones.SingleAsync(x => x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer)).FechaCreacion;

        // Se le entrega a un chofer: deja de esperar.
        await PasarAAsync(e, envio, EstadoEnvioCodigos.EntregadoAChofer, avisadoEn.AddMinutes(5));
        Assert.DoesNotContain((await Campana(db, Transportacion(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer);

        // El chofer lo devuelve: vuelve a EN_TRANSPORTACION, pero este aviso ya se atendió.
        await PasarAAsync(e, envio, EstadoEnvioCodigos.EnTransportacion, avisadoEn.AddMinutes(10));
        Assert.DoesNotContain((await Campana(db, Transportacion(db))).Items, x => x.Tipo == AvisosDeCustodia.TipoPorAsignarChofer);
    }

    private static async Task DespacharAsync(SistemaEnviosDbContext db, Envio envio)
    {
        db.ChangeTracker.Clear();
        var u = FakeUserContext.Global(Guid.NewGuid());
        var r = await new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u))
            .DespacharDesdeTecnologiaAsync(envio.EnvioId);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    /// <summary>Cambia el estado con su historial, sin pasar por un servicio: lo que importa es la regla del aviso.</summary>
    private static async Task PasarAAsync(EscenarioCustodia e, Envio envio, string estado, DateTime fecha)
    {
        e.Db.ChangeTracker.Clear();
        var recargado = await e.Db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recargado.EstadoEnvioId = e.Estados[estado].EstadoEnvioId;
        e.Db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId, EstadoEnvioId = e.Estados[estado].EstadoEnvioId,
            UsuarioId = Guid.NewGuid(), Fecha = fecha, FechaCreacion = fecha
        });
        await e.Db.SaveChangesAsync();
        e.Db.ChangeTracker.Clear();
    }

    private static async Task<PaginaResponse<NotificacionResponse>> Campana(SistemaEnviosDbContext db, IUserContext u)
    {
        db.ChangeTracker.Clear();
        var r = await new NotificacionService(db, u, AlcanceDePrueba.Crear(db, u))
            .ListarMiasAsync(new ConsultarMisNotificacionesRequest());
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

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
