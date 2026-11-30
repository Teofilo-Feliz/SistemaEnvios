using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Confirmación de la entrega en la sede, Fase 1: el estado PENDIENTE_RECEPCION_TRANSPORTACION
/// existe y el dominio lo conoce. Los equipos ya están en la sede (Transportación), el envío
/// sigue a cargo del chofer y solo los flujos del chofer y de Transportación lo mueven.
/// </summary>
public sealed class DominioEntregaSedeTests
{
    private const string Pendiente = EstadoEnvioCodigos.PendienteRecepcionTransportacion;
    private const string NoAMano = "La entrega en la sede la registra el chofer y la confirma Transportación desde su pantalla, no a mano.";

    [Fact]
    public void EstadoPendienteSede_EstaEnEquiposEnTransportacionYEtapasTransportacion()
    {
        Assert.Equal("PENDIENTE_RECEPCION_TRANSPORTACION", Pendiente);
        Assert.Contains(Pendiente, EstadoEnvioCodigos.EquiposEnTransportacion);
        Assert.Contains(Pendiente, EstadoEnvioCodigos.EtapasTransportacion);
    }

    [Fact]
    public void EstadoPendienteSede_NoEstaEnEtapasTramite()
    {
        Assert.DoesNotContain(Pendiente, EstadoEnvioCodigos.EtapasTramite);
        Assert.DoesNotContain(Pendiente, EstadoEnvioCodigos.DePaso);
        Assert.DoesNotContain(Pendiente, EstadoEnvioCodigos.EquiposAunEnOrigen);
    }

    [Fact]
    public void ConstantesNuevas_TienenSusCodigos()
    {
        Assert.Equal("RECEPCION_TRANSPORTACION", TiposEventoCustodia.RecepcionTransportacion);
        Assert.Equal("ALERTA_SEDE_SIN_CONFIRMAR", TiposEventoCustodia.AlertaSedeSinConfirmar);
        Assert.True(TiposEventoCustodia.Titulos.ContainsKey(TiposEventoCustodia.RecepcionTransportacion));
        Assert.True(TiposEventoCustodia.Titulos.ContainsKey(TiposEventoCustodia.AlertaSedeSinConfirmar));
        Assert.Equal("MIN_ALERTA_CONFIRMACION_SEDE", ParametrosSistemaCodigos.MinAlertaConfirmacionSede);
        Assert.DoesNotContain(ParametrosSistemaCodigos.MinAlertaConfirmacionSede, ParametrosSistemaCodigos.DeGlpi);
        Assert.Equal(1, (int)Domain.Enums.ViaRecepcionSedeEnum.Qr);
        Assert.Equal(2, (int)Domain.Enums.ViaRecepcionSedeEnum.Bandeja);
        Assert.Equal(3, (int)Domain.Enums.ViaRecepcionSedeEnum.EnNombreDelChofer);
    }

    [Fact]
    public async Task CambioManual_APendienteSede_Rechazado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // Sin asignación activa (flujo anterior): así el guardia del chofer a cargo no lo cubre y
        // se prueba que es el estado de destino lo que se rechaza.
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);

        var r = await Estados(db).CambiarAsync(new CambiarEstadoEnvioRequest
        { EnvioId = envio.EnvioId, EstadoDestinoId = e.Estados[Pendiente].EstadoEnvioId });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(NoAMano, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId).ToListAsync());
    }

    [Fact]
    public async Task CambioManual_DePendienteSedeARecibido_Rechazado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // Sin asignación activa: el envío quedó en el estado sin chofer a cargo (dato viejo). Aun
        // así, pasarlo a RECIBIDO_TRANSPORTACION es la confirmación de Transportación, no un cambio a mano.
        var envio = await e.EnvioAsync(Pendiente);

        var r = await Estados(db).CambiarAsync(new CambiarEstadoEnvioRequest
        {
            EnvioId = envio.EnvioId,
            EstadoDestinoId = e.Estados[EstadoEnvioCodigos.RecibidoPorTransportacion].EstadoEnvioId
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(NoAMano, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(Pendiente, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.HistorialEstadosEnvio.Where(x => x.EnvioId == envio.EnvioId).ToListAsync());
    }

    [Fact]
    public async Task Ubicacion_PendienteSede_EsElDestino()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EnTransito));

        // La máquina de estados (el camino del chofer, Fase 2) registra el paso en la sede.
        var r = await new MaquinaEstados(db).AplicarAsync(envio, Pendiente, EscenarioCustodia.UsuarioChofer, DateTime.UtcNow, "x", default);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(envio.UbicacionDestinoId, Assert.Single(db.HistorialEstadosEnvio.Local).UbicacionId);

        // EstadoEnvioService usa el mismo criterio. El cambio manual a este estado está prohibido,
        // así que se consulta su regla directamente.
        var determinar = typeof(EstadoEnvioService).GetMethod("DeterminarUbicacion", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(envio.UbicacionDestinoId, (int)determinar.Invoke(null, [envio, Pendiente])!);
    }

    private static EstadoEnvioService Estados(SistemaEnviosDbContext db)
    {
        var u = FakeUserContext.Global(Guid.NewGuid());
        return new EstadoEnvioService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u));
    }
}
