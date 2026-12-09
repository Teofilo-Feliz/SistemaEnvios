using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Dashboard;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La recepción por lote de Tecnología con Trámite y Archivo de por medio: lo que Trámite entregó o
/// trae sin haber marcado la entrega se queda fuera, porque se recibe en «Recibir de Trámite». Lo
/// que sigue en Transportación también: recibirlo sin Trámite exige un motivo, y eso se dice envío
/// por envío. El respaldo ya abierto con su motivo sí lo termina el lote.
/// </summary>
public sealed class RecepcionLoteConTramiteTests
{
    private const string RolTramite = "Tramite y Archivo";
    private const string RolTecnologia = "Soporte Técnico";
    private const string DeTramite = "Este envío lo entregó Trámite y Archivo: recíbelo en «Recibir de Trámite».";
    private static readonly Guid UsuarioTecnologia = Guid.Parse("7ec07ec0-0000-4000-8000-000000000011");
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);

    [Fact]
    public async Task Lote_EntregadoTecnologia_SeOmite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, envio);
        await EntregarAsync(db, envio);
        var eventosAntes = await db.EventosCustodia.CountAsync();

        var r = await Recepciones(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envio.EnvioId] });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.Recibidos);
        var omitido = Assert.Single(r.Value.Omitidos);
        Assert.Equal((envio.EnvioId, envio.NumeroEnvio, DeTramite), (omitido.EnvioId, omitido.NumeroEnvio, omitido.Motivo));
        db.ChangeTracker.Clear();
        // Sigue por confirmar, sin recepción y con la entrega de Trámite intacta.
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        Assert.Empty(await db.Recepciones.ToListAsync());
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Null(traslado.EntregadoPorUsuarioId);
        Assert.Equal(eventosAntes, await db.EventosCustodia.CountAsync());
    }

    [Fact]
    public async Task Lote_RecibidoTramite_SeOmite()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, envio);

        var r = await Recepciones(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envio.EnvioId] });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.Recibidos);
        Assert.Equal(DeTramite, Assert.Single(r.Value.Omitidos).Motivo);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        // Sin el atajo: la entrega no queda anotada a nombre de Tecnología.
        var traslado = await db.TrasladosTramite.SingleAsync();
        Assert.True(traslado.Activo);
        Assert.Null(traslado.FechaEntrega);
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EntregaTecnologiaTramite).ToListAsync());
    }

    [Fact]
    public async Task Lote_MezclaEntregadoYEnTransportacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var entregado = await e.EnvioEnTransportacionAsync(1);
        var enTransportacion = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, entregado);
        await EntregarAsync(db, entregado);
        var avisosAntes = await db.Notificaciones.CountAsync();

        var r = await Recepciones(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [entregado.EnvioId, enTransportacion.EnvioId] });

        // Cada uno se omite con su motivo: el de Trámite va a «Recibir de Trámite», el que sigue en
        // Transportación a la recepción individual con motivo.
        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.Recibidos);
        Assert.Equal(
            [
                (entregado.EnvioId, entregado.NumeroEnvio, DeTramite),
                (enTransportacion.EnvioId, enTransportacion.NumeroEnvio,
                    $"El envío {enTransportacion.NumeroEnvio} no lo ha recogido Trámite y Archivo: recíbelo de forma individual indicando el motivo.")
            ],
            r.Value.Omitidos.Select(x => (x.EnvioId, x.NumeroEnvio, x.Motivo)));
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia, (await e.RecargarAsync(entregado)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTransportacion, (await e.RecargarAsync(enTransportacion)).EstadoEnvio.Codigo);
        Assert.False(await db.Recepciones.AnyAsync(x => x.EnvioId == enTransportacion.EnvioId));
        Assert.Empty(await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.RecepcionSinTramite).ToListAsync());
        Assert.Equal(avisosAntes, await db.Notificaciones.CountAsync());
    }

    [Fact]
    public async Task Lote_RespaldoYaAbiertoConMotivo_SeCompleta()
    {
        // El motivo ya se dio al abrir la recepción de respaldo: el lote puede terminarla.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        var recepciones = Recepciones(db);
        Assert.True((await recepciones.CrearAsync(new CrearRecepcionRequest
        { EnvioId = envio.EnvioId, MotivoSinTramite = "Trámite no vino hoy" })).IsSuccess);
        db.ChangeTracker.Clear();

        var r = await Recepciones(db).RecibirLoteAsync(new RecibirLoteRequest { EnvioIds = [envio.EnvioId] });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([envio.EnvioId], r.Value!.Recibidos);
        db.ChangeTracker.Clear();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Dashboard_CuentaEntregadoTecnologiaComoPendiente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATecnologia);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion);
        await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);
        IUserContext u = FakeUserContext.Global(Guid.NewGuid());

        var r = await new DashboardService(db, AlcanceDePrueba.Crear(db, u), u, SemaforoDePrueba.Crear(db)).ObtenerAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(3, r.Value!.Summary.PendientesRecepcion);
    }

    private static async Task RecogerAsync(SistemaEnviosDbContext db, Envio envio)
    {
        var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync();
        var request = new RecogerRequest
        {
            Envios =
            [
                new RecogerEnvioRequest
                {
                    EnvioId = envio.EnvioId,
                    Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                }
            ]
        };
        var r = await Tramite(db).RecogerAsync(request, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static async Task EntregarAsync(SistemaEnviosDbContext db, Envio envio)
    {
        var r = await Tramite(db).EntregarAsync(new EntregarTramiteRequest { EnvioIds = [envio.EnvioId] }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    private static TramiteService Tramite(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(EscenarioCustodia.UsuarioTramite, "Ana Mercedes Peña", [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    private static RecepcionService Recepciones(SistemaEnviosDbContext db)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTecnologia))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTecnologia, Perfil = (byte)PerfilAlcance.Tecnologia });
            db.SaveChanges();
        }
        IUserContext u = FakeUserContext.ConRoles(UsuarioTecnologia, RolTecnologia, 1, RolTecnologia);
        return new RecepcionService(db, new UnitOfWork(db),
            new CrearRecepcionRequestValidator(), new VerificarEquipoRequestValidator(),
            new AsignarTecnicoRequestValidator(), u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)));
    }
}
