using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Repaso final antes de rediseñar la vista del chofer: los "menores" que quedaron anotados en
/// las fases 5 a 7 y que, mirados de cerca, eran errores de trazabilidad.
/// </summary>
public sealed class RevisionFinalCustodiaTests
{
    // El chofer reportó la avería; Transportación decide pasarlo a otro chofer. Es el desenlace
    // de ese mismo problema: antes se abría una segunda incidencia y la del chofer quedaba suelta.
    [Fact]
    public async Task CambioDeChoferTrasUnReporte_UsaLaMismaIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = "Se rompió el clutch." }, Flota);
        db.ChangeTracker.Clear();
        var reportada = await db.Incidencias.SingleAsync();

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Single(await db.Incidencias.ToListAsync());
        Assert.Equal(reportada.IncidenciaId, (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).IncidenciaId);
    }

    // Transportación pasó el envío a José y, antes de que confirmara, se lo pasó a Luis. En
    // "Envíos en ruta" sigue siendo de Ramón, y desde cuando él lo confirmó (antes salía "—").
    [Fact]
    public async Task CambioPendienteCambiadoOtraVez_SigueMostrandoAlAnteriorYDesdeCuando()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var desde = (await db.AsignacionesChofer.SingleAsync()).FechaConfirmacion;
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var luis = new SistemaEnvios.Domain.Entities.ChoferInterno { NombreCompleto = "Luis Tercero", NumeroEmpleado = "EMP-4103", Activo = true, UsuarioId = Guid.NewGuid() };
        db.ChoferesInternos.Add(luis);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var transporte = await db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var u = Transportacion();
        var otraVez = await new SistemaEnvios.Infrastructure.Services.Transportes.TransporteService(db, new SistemaEnvios.Infrastructure.Persistence.UnitOfWork(db),
                new SistemaEnvios.Application.Validators.Transportes.CrearTransporteRequestValidator(),
                new SistemaEnvios.Application.Validators.Transportes.ActualizarTransporteRequestValidator(), u, SistemaEnvios.Tests.Security.AlcanceDePrueba.Crear(db, u))
            .ActualizarAsync(new SistemaEnvios.Application.DTOs.Transportes.ActualizarTransporteRequest
            { TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoInterno.TipoTransporteId, ChoferInternoId = luis.ChoferInternoId });
        Assert.True(otraVez.IsSuccess, otraVez.Error);
        db.ChangeTracker.Clear();

        var r = await Entregas(db, Transportacion()).ListarEnRutaAsync();

        var fila = Assert.Single(r.Value!);
        Assert.Equal(("Ramón Castillo", "Luis Tercero"), (fila.ChoferActual, fila.ChoferEnEspera));
        Assert.Equal(desde, fila.Desde);
    }

    // Sin reporte previo (en tránsito), el cambio sí abre su propia incidencia.
    [Fact]
    public async Task CambioDeChoferSinReporte_AbreSuIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Single(await db.Incidencias.ToListAsync());
    }

    // --- Textos largos: lo que escribe el usuario más el prefijo del sistema no cabe ---

    // Historial.Observaciones es NVARCHAR(2000): un reporte de 1995 caracteres con el prefijo
    // "Problema en el camino con el chofer…" daba un 500 en SQL Server (InMemory no lo nota).
    [Fact]
    public async Task ReporteLargo_ElHistorialSeRecortaA2000()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);

        var r = await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = new string('x', 1995) }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.All(await db.HistorialEstadosEnvio.ToListAsync(), h => Assert.True((h.Observaciones?.Length ?? 0) <= 2000));
    }

    // --- El anterior responde mientras el cambio está pendiente ---

    [Fact]
    public async Task CambioPendiente_NoSePuedeDesactivarAlChoferAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        var r = await Catalogo(db).CambiarChoferActivoAsync(e.Chofer.ChoferInternoId, false);

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task CambioPendiente_NoSePuedeRevincularAlChoferAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));

        // Con un código con el que nadie ha entrado se quedaría sin usuario: sería cambiar su persona.
        var r = await Catalogo(db).ActualizarChoferAsync(new SistemaEnvios.Application.DTOs.Transportes.GuardarChoferInternoRequest
        {
            ChoferInternoId = e.Chofer.ChoferInternoId, NombreCompleto = e.Chofer.NombreCompleto, NumeroEmpleado = "EMP-9999"
        });

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Conflict, r.ErrorType);
    }

    // --- Salidas que faltaban ---

    // El cambio de chofer quedó pendiente (José escaneó y no confirmó) y el camión de Ramón ya
    // está arreglado: Transportación lo anula y el envío sigue con Ramón.
    [Fact]
    public async Task AnularCambioPendiente_VuelveAlChoferAnterior()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        db.ChangeTracker.Clear();

        var r = await Entregas(db, Transportacion()).AnularEntregaPendienteAsync(envio.EnvioId,
            new MotivoRequest { Motivo = "Ya repararon el camión de Ramón." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.IncidenciaEnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal((e.Chofer.ChoferInternoId, ResultadoAsignacionChoferEnum.Confirmada), (activa.ChoferInternoId, activa.Resultado));
        Assert.Single(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.AnulacionEntrega).ToListAsync());
    }

    // El chofer escaneó en la filial y se fue sin confirmar ni rechazar: la entrega se anula y
    // el envío vuelve a la filial, con el motivo y quién lo hizo.
    [Fact]
    public async Task AnularEntregaPendiente_VuelveAlOrigen()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);

        var r = await Entregas(db, Transportacion()).AnularEntregaPendienteAsync(envio.EnvioId,
            new MotivoRequest { Motivo = "El chofer se fue sin llevarlo." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnFilial, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.False(await db.AsignacionesChofer.AnyAsync(x => x.Activa));
    }

    [Fact]
    public async Task AnularEntregaPendiente_LaFilialNoPuede()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        var filial = SistemaEnvios.Tests.Security.FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial,
            "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await Entregas(db, filial).AnularEntregaPendienteAsync(envio.EnvioId, new MotivoRequest { Motivo = "x" });

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Forbidden, r.ErrorType);
    }

    // El chofer marcó "Entregué en la filial" por error (o en otra filial): Transportación lo
    // deshace y el envío vuelve a estar en camino con él.
    [Fact]
    public async Task DeshacerEntregaEnFilial_VuelveATransitoConElMismoChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, EstadoEnvioCodigos.PendienteRecepcionFilial);
        var a = await db.AsignacionesChofer.SingleAsync();
        a.FechaEntregaDestino = DateTime.UtcNow;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Entregas(db, Transportacion()).DeshacerEntregaEnFilialAsync(envio.EnvioId,
            new MotivoRequest { Motivo = "Lo marcó en la filial equivocada." });

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Null(activa.FechaEntregaDestino);
        Assert.Equal(e.Chofer.ChoferInternoId, activa.ChoferInternoId);
    }

    private static SistemaEnvios.Infrastructure.Services.Transportes.CatalogoTransporteService Catalogo(
        SistemaEnvios.Infrastructure.Persistence.SistemaEnviosDbContext db) => VinculoChoferUsuarioTests.Servicio(db);

    // --- Menores de la revisión ---

    // Los avisos de "envío listo para retirar" traen envíos de todas las filiales: son de Tecnología.
    [Fact]
    public async Task AvisosDeTecnologia_LaFilialNoLosLee()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var filial = SistemaEnvios.Tests.Security.FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial,
            "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

        var r = await new SistemaEnvios.Infrastructure.Services.Notificaciones.NotificacionService(db, filial,
                SistemaEnvios.Tests.Security.AlcanceDePrueba.Crear(db, filial))
            .ListarAsync(new SistemaEnvios.Application.DTOs.Notificaciones.ConsultarNotificacionesRequest());

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Forbidden, r.ErrorType);
    }

    // Por "editar transporte" también se puede cambiar el chofer de un cambio en ruta pendiente:
    // el nuevo necesita usuario para confirmar en el camino, igual que en "Cambiar chofer".
    [Fact]
    public async Task CambioEnRutaPorEditarTransporte_ChoferSinUsuario_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var sinUsuario = new SistemaEnvios.Domain.Entities.ChoferInterno { NombreCompleto = "Sin Usuario", NumeroEmpleado = "EMP-4199", Activo = true };
        db.ChoferesInternos.Add(sinUsuario);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var transporte = await db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        var u = Transportacion();

        var r = await new SistemaEnvios.Infrastructure.Services.Transportes.TransporteService(db, new SistemaEnvios.Infrastructure.Persistence.UnitOfWork(db),
                new SistemaEnvios.Application.Validators.Transportes.CrearTransporteRequestValidator(),
                new SistemaEnvios.Application.Validators.Transportes.ActualizarTransporteRequestValidator(), u, SistemaEnvios.Tests.Security.AlcanceDePrueba.Crear(db, u))
            .ActualizarAsync(new SistemaEnvios.Application.DTOs.Transportes.ActualizarTransporteRequest
            { TransporteId = transporte.TransporteId, TipoTransporteId = e.TipoInterno.TipoTransporteId, ChoferInternoId = sinUsuario.ChoferInternoId });

        Assert.Equal(SistemaEnvios.Application.Common.ErrorType.Validation, r.ErrorType);
    }

    // José escaneó el QR del cambio y no confirma: mientras tanto responde Ramón (no quien
    // entregó en la filial), y el aviso es para Transportación, no para la filial.
    [Fact]
    public async Task AlertaDeEscaneoEnUnCambioEnRuta_NombraAlAnterior_YSoloATransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        var envio = await EnCaminoAsync(e);
        await Entregas(db, Transportacion()).CambiarChoferEnRutaAsync(envio.EnvioId, Pedido(e.OtroChofer));
        var pendiente = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        var ahora = DateTime.UtcNow.AddMinutes(1);
        pendiente.FechaPrimerEscaneo = ahora.AddMinutes(-40);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await ProcesadorAlertasCustodiaTests.Procesador(db, new RelojDePrueba(ahora)).RevisarAsync(default);

        var aviso = Assert.Single(await db.Notificaciones.Where(x => x.Tipo == SistemaEnvios.Infrastructure.Services.Custodia.AvisosDeCustodia.TipoEscaneoSinConfirmar).ToListAsync());
        Assert.Equal(SistemaEnvios.Infrastructure.Services.Custodia.AvisosDeCustodia.DestinoTransportacion, aviso.DestinatarioRol);
        Assert.Contains("Ramón Castillo", aviso.Mensaje);
    }
}
