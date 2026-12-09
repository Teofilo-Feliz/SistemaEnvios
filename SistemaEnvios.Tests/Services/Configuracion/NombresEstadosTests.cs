using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SistemaEnvios.Api.Controllers.Estados;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Infrastructure;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Nombres de los estados (sección Nombres de los estados de Configuración). El sistema decide por
/// el código; el nombre es solo el texto. Cada movimiento del historial guarda el nombre que el
/// estado tenía en ese momento (opción A del diseño): renombrar no reescribe el pasado.
/// </summary>
public sealed class NombresEstadosTests
{
    private static readonly Guid Transportista = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000005");
    private static IUserContext Global => ModuloConfiguracionTests.Global;
    private static IUserContext DeTransportacion =>
        FakeUserContext.ConRoles(Transportista, "Encargado Transportación", 1, "Encargado Transportación");

    // ───────────── Historial ─────────────

    [Fact]
    public async Task Renombrar_historialPasadoConservaNombre()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorChofer));
        Assert.True((await new MaquinaEstados(db).AplicarAsync(
            envio, EstadoEnvioCodigos.EnTransito, Global.UserId!.Value, DateTime.UtcNow, "Salió.", default)).IsSuccess);
        await db.SaveChangesAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId;

        var r = await Servicio(db).RenombrarAsync(enTransito, new RenombrarEstadoRequest { Nombre = "Con el chofer" });

        Assert.True(r.IsSuccess, r.Error);
        var historial = await new HistorialEstadoEnvioService(db, AlcanceDePrueba.Crear(db, Global))
            .ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple());
        Assert.Equal("En tránsito", historial.Value!.Items.Single(x => x.EstadoEnvioId == enTransito).NombreEstado);
        var estado = await new EstadoEnvioService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global))
            .ObtenerAsync(enTransito);
        Assert.Equal("Con el chofer", estado.Value!.Nombre);
    }

    [Fact]
    public async Task MovimientoNuevo_seSellaConNombreVigente()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId;
        Assert.True((await Servicio(db).RenombrarAsync(enTransito, new RenombrarEstadoRequest { Nombre = "Con el chofer" })).IsSuccess);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorChofer));

        // Las inserciones no saben nada del nombre (MaquinaEstados, EnvioService, EstadoEnvioService,
        // CierreRecepcion): lo pone el interceptor al guardar.
        Assert.True((await new MaquinaEstados(db).AplicarAsync(
            envio, EstadoEnvioCodigos.EnTransito, Global.UserId!.Value, DateTime.UtcNow, "Salió.", default)).IsSuccess);
        await db.SaveChangesAsync();

        Assert.Equal("Con el chofer", (await db.HistorialEstadosEnvio.AsNoTracking().SingleAsync()).NombreEstado);
    }

    [Fact]
    public async Task Interceptor_sellaConNavegacionConIdYSinRastrear()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var enFilial = e.Estados[EstadoEnvioCodigos.EnFilial];

        // Con la navegación (como EnvioService al crear) y solo con el id (como CierreRecepcion).
        db.HistorialEstadosEnvio.Add(Movimiento(envio, enFilial.EstadoEnvioId, estado: enFilial));
        db.HistorialEstadosEnvio.Add(Movimiento(envio, e.Estados[EstadoEnvioCodigos.EntregadoAChofer].EstadoEnvioId));
        await db.SaveChangesAsync();

        // Sin el estado en memoria: lo busca en la base. Y por la vía sincrónica.
        db.ChangeTracker.Clear();
        db.HistorialEstadosEnvio.Add(Movimiento(envio, e.Estados[EstadoEnvioCodigos.RecibidoPorChofer].EstadoEnvioId));
        db.SaveChanges();

        var nombres = await db.HistorialEstadosEnvio.AsNoTracking().OrderBy(x => x.HistorialEstadoEnvioId)
            .Select(x => x.NombreEstado).ToListAsync();
        Assert.Equal(["En filial", "Entregado a chofer", "Recibido por chofer"], nombres);
    }

    [Fact]
    public async Task LaApi_registraElInterceptorEnElContexto()
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SistemaEnvios"] = "Server=.;Database=NoExiste;Trusted_Connection=True;TrustServerCertificate=True",
            // AddInfrastructure exige la configuración de GLPI; no se conecta a nada.
            ["Glpi:BaseUrl"] = "http://glpi.invalid/apirest.php",
            ["Glpi:AppToken"] = "x",
            ["Glpi:Username"] = "x",
            ["Glpi:Password"] = "x"
        }).Build();
        await using var proveedor = new ServiceCollection().AddLogging().AddInfrastructure(configuracion).BuildServiceProvider();
        await using var alcance = proveedor.CreateAsyncScope();

        var db = alcance.ServiceProvider.GetRequiredService<SistemaEnviosDbContext>();

        var interceptores = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!.Interceptors;
        Assert.Contains(interceptores!, x => x is SelloNombreEstadoInterceptor);
    }

    [Fact]
    public async Task Interceptor_noPisaUnNombreYaPuesto()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        var movimiento = Movimiento(envio, e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId);
        movimiento.NombreEstado = "Nombre de antes";

        db.HistorialEstadosEnvio.Add(movimiento);
        await db.SaveChangesAsync();

        Assert.Equal("Nombre de antes", (await db.HistorialEstadosEnvio.AsNoTracking().SingleAsync()).NombreEstado);
    }

    [Fact]
    public async Task HistorialDelEquipo_viajeTerminadoConservaNombre_enCursoLlevaElVigente()
    {
        var (db, e) = await EscenarioAsync();
        var terminado = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, DireccionEnvioEnum.HaciaFilial, equipos: 1));
        Assert.True((await new MaquinaEstados(db).AplicarAsync(
            terminado, EstadoEnvioCodigos.RecibidoEnFilial, Global.UserId!.Value, DateTime.UtcNow, "Llegó.", default)).IsSuccess);
        await db.SaveChangesAsync();
        var enCurso = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, equipos: 1);
        var servicio = Servicio(db);
        await servicio.RenombrarAsync(e.Estados[EstadoEnvioCodigos.RecibidoEnFilial].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "Entregado en la filial" });
        await servicio.RenombrarAsync(e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "Con el chofer" });

        var equipos = new EquipoService(db, new UnitOfWork(db), new CrearEquipoRequestValidator(),
            new ActualizarEquipoRequestValidator(), Global, AlcanceDePrueba.Crear(db, Global));
        var viajeTerminado = await equipos.ListarViajesAsync(await EquipoDeAsync(db, terminado), new ParametrosPaginaSimple());
        var viajeEnCurso = await equipos.ListarViajesAsync(await EquipoDeAsync(db, enCurso), new ParametrosPaginaSimple());

        Assert.Equal("Recibido en filial", viajeTerminado.Value!.Items.Single().EstadoNombre);
        Assert.Equal("Con el chofer", viajeEnCurso.Value!.Items.Single().EstadoNombre);
    }

    [Fact]
    public async Task LineaDeTiempoDelMonitor_conservaNombreDelPaso()
    {
        var (db, e) = await EscenarioAsync();
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorChofer));
        Assert.True((await new MaquinaEstados(db).AplicarAsync(
            envio, EstadoEnvioCodigos.EnTransito, Global.UserId!.Value, DateTime.UtcNow, "Salió.", default)).IsSuccess);
        await db.SaveChangesAsync();
        await Servicio(db).RenombrarAsync(e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "Con el chofer" });

        var alcance = AlcanceDePrueba.Crear(db, Global);
        var linea = await new MonitorCustodiaService(db, alcance, new NotificacionService(db, Global, alcance), TimeProvider.System)
            .ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.True(linea.IsSuccess, linea.Error);
        Assert.Equal("En tránsito", linea.Value!.Single(x => x.Clase == "ESTADO" && x.Codigo == EstadoEnvioCodigos.EnTransito).Titulo);
    }

    [Fact]
    public async Task MovimientoSinNombre_delCodigoViejo_seLeeConElNombreVigente()
    {
        // Entre la primera corrida del script y la publicación, el código viejo inserta movimientos
        // sin NombreEstado (la columna queda NULL hasta la segunda corrida). EF la mapea opcional y
        // cada pantalla los lee con el nombre vigente de su estado.
        var (db, e) = await EscenarioAsync();
        Assert.True(db.Model.FindEntityType(typeof(HistorialEstadoEnvio))!.FindProperty(nameof(HistorialEstadoEnvio.NombreEstado))!.IsNullable);
        var envio = await e.RecargarAsync(await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorChofer));
        Assert.True((await new MaquinaEstados(db).AplicarAsync(
            envio, EstadoEnvioCodigos.EnTransito, Global.UserId!.Value, DateTime.UtcNow, "Salió.", default)).IsSuccess);
        await db.SaveChangesAsync();
        // Como lo dejó el código viejo: sin nombre (el interceptor solo sella lo que se agrega).
        var movimiento = await db.HistorialEstadosEnvio.SingleAsync();
        movimiento.NombreEstado = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId;

        var alcance = AlcanceDePrueba.Crear(db, Global);
        var historial = await new HistorialEstadoEnvioService(db, alcance).ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple());
        var linea = await new MonitorCustodiaService(db, alcance, new NotificacionService(db, Global, alcance), TimeProvider.System)
            .ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.Equal("En tránsito", historial.Value!.Items.Single(x => x.EstadoEnvioId == enTransito).NombreEstado);
        Assert.Equal("En tránsito", linea.Value!.Single(x => x.Clase == "ESTADO" && x.Codigo == EstadoEnvioCodigos.EnTransito).Titulo);
    }

    // ───────────── Leer los nombres (GET /api/estados-envio/nombres) ─────────────

    [Theory]
    [InlineData(PermissionNames.TransportesChofer)]
    [InlineData(PermissionNames.TramiteTraslado)]
    public async Task Nombres_usuarioSinConsultarEnvios_200(string permiso)
    {
        // Las etiquetas del chofer y de Trámite también salen de la base: sin envios.consultar
        // pasan la autorización de Nombres (y solo de Nombres) y reciben la lista.
        var usuario = UsuarioCon(permiso);
        Assert.True(await AutorizadoAsync(usuario, nameof(EstadosEnvioController.Nombres)));
        Assert.False(await AutorizadoAsync(usuario, nameof(EstadosEnvioController.Listar)));
        Assert.False(await AutorizadoAsync(new ClaimsPrincipal(new ClaimsIdentity()), nameof(EstadosEnvioController.Nombres)));

        var (db, _) = await EscenarioAsync();
        var controlador = new EstadosEnvioController(null!, null!, Servicio(db, DeTransportacion), null!);

        var ok = Assert.IsType<OkObjectResult>(await controlador.Nombres(default));

        Assert.Equal(StatusCodes.Status200OK, ok.StatusCode);
        var lista = Assert.IsAssignableFrom<IReadOnlyList<NombreEstadoResponse>>(ok.Value);
        Assert.Equal(await db.EstadosEnvio.CountAsync(), lista.Count);
        var enTransito = lista.Single(x => x.Codigo == EstadoEnvioCodigos.EnTransito);
        Assert.Equal("En tránsito", enTransito.Nombre);
        // Por id, como la tabla; incluidos los retirados.
        var ids = await db.EstadosEnvio.OrderBy(x => x.EstadoEnvioId).Select(x => x.Codigo).ToListAsync();
        Assert.Equal(ids, lista.Select(x => x.Codigo));
    }

    [Fact]
    public async Task Nombres_traenHorasAtrasado()
    {
        // La lista de envíos esconde "Solo atrasados" mientras ninguna etapa tenga tiempo de
        // Atrasado: lo sabe por esta misma lista, que ya piden todas las pantallas.
        var (db, _) = await EscenarioAsync();
        var lista = await Servicio(db).ListarAsync();
        Assert.All(lista, x => Assert.Null(x.HorasAtrasado));

        var enTransito = await db.EstadosEnvio.SingleAsync(x => x.Codigo == EstadoEnvioCodigos.EnTransito);
        enTransito.HorasAtrasado = 48;
        await db.SaveChangesAsync();

        lista = await Servicio(db).ListarAsync();
        Assert.Equal(48, lista.Single(x => x.Codigo == EstadoEnvioCodigos.EnTransito).HorasAtrasado);
        Assert.Single(lista, x => x.HorasAtrasado is not null);
    }

    /// <summary>Política de la acción (y de la clase, si la hubiera) más la FallbackPolicy: sesión iniciada.</summary>
    private static async Task<bool> AutorizadoAsync(ClaimsPrincipal usuario, string accion)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationAuthorization();
        await using var provider = services.BuildServiceProvider();
        var autorizacion = provider.GetRequiredService<IAuthorizationService>();
        var opciones = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthorizationOptions>>().Value;

        if (!(await autorizacion.AuthorizeAsync(usuario, null, opciones.FallbackPolicy!)).Succeeded) return false;
        var politicas = typeof(EstadosEnvioController).GetCustomAttributes<AuthorizeAttribute>()
            .Concat(typeof(EstadosEnvioController).GetMethod(accion)!.GetCustomAttributes<AuthorizeAttribute>())
            .Select(x => x.Policy)
            .Where(x => !string.IsNullOrWhiteSpace(x));
        foreach (var politica in politicas)
            if (!(await autorizacion.AuthorizeAsync(usuario, null, politica!)).Succeeded)
                return false;
        return true;
    }

    private static ClaimsPrincipal UsuarioCon(string permiso) =>
        new(new ClaimsIdentity([new Claim("permissions", permiso)], "Prueba"));

    // ───────────── Renombrar ─────────────

    [Fact]
    public async Task NombreRepetido_400()
    {
        var (db, e) = await EscenarioAsync();
        var enFilial = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId;

        // Sin distinguir mayúsculas: "EN TRÁNSITO" es el mismo nombre que "En tránsito".
        var r = await Servicio(db).RenombrarAsync(enFilial, new RenombrarEstadoRequest { Nombre = "  EN TRÁNSITO " });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Ya hay un estado con ese nombre.", r.Error);
        Assert.Equal("En filial", (await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == enFilial)).Nombre);
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task NombreVacio_400()
    {
        var (db, e) = await EscenarioAsync();
        var id = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId;

        var vacio = await Servicio(db).RenombrarAsync(id, new RenombrarEstadoRequest { Nombre = "   " });
        var largo = await Servicio(db).RenombrarAsync(id, new RenombrarEstadoRequest { Nombre = new string('a', 101) });
        var descripcionLarga = await Servicio(db).RenombrarAsync(id,
            new RenombrarEstadoRequest { Nombre = "En la filial", Descripcion = new string('a', 501) });

        Assert.Equal(ErrorType.Validation, vacio.ErrorType);
        Assert.Equal("Escriba el nombre del estado.", vacio.Error);
        Assert.Equal(ErrorType.Validation, largo.ErrorType);
        Assert.Equal(ErrorType.Validation, descripcionLarga.ErrorType);
        Assert.Equal("En filial", (await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == id)).Nombre);
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task NoGlobal_403()
    {
        var (db, e) = await EscenarioAsync();
        var id = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId;

        var r = await Servicio(db, DeTransportacion).RenombrarAsync(id, new RenombrarEstadoRequest { Nombre = "En la filial" });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.Equal("En filial", (await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == id)).Nombre);
        Assert.Empty(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task EstadoInexistente_404()
    {
        var (db, _) = await EscenarioAsync();

        var r = await Servicio(db).RenombrarAsync(99999, new RenombrarEstadoRequest { Nombre = "Otro" });

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    [Fact]
    public async Task Renombrar_registraAntesYDespues()
    {
        var (db, e) = await EscenarioAsync();
        var id = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId;
        var servicio = Servicio(db);

        var r = await servicio.RenombrarAsync(id,
            new RenombrarEstadoRequest { Nombre = " En  la filial ", Descripcion = "Se prepara en la filial." });
        // Sin cambio real, sin historial.
        await servicio.RenombrarAsync(id, new RenombrarEstadoRequest { Nombre = "En la filial", Descripcion = "Se prepara en la filial." });

        Assert.True(r.IsSuccess, r.Error);
        var estado = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == id);
        Assert.Equal(("En la filial", "Se prepara en la filial."), (estado.Nombre, estado.Descripcion));
        var cambios = await db.CambiosConfiguracion.OrderBy(x => x.CambioConfiguracionId).ToListAsync();
        Assert.Equal(2, cambios.Count);
        Assert.All(cambios, x => Assert.Equal(SeccionesConfiguracion.NombresEstados, x.Seccion));
        Assert.All(cambios, x => Assert.Equal(Global.UserId, x.UsuarioId));
        Assert.Equal(("En filial", "En la filial"), (cambios[0].ValorAnterior, cambios[0].ValorNuevo));
        Assert.Equal((null, "Se prepara en la filial."), (cambios[1].ValorAnterior, cambios[1].ValorNuevo));
        Assert.Contains(SeccionesConfiguracion.NombresEstados, SeccionesConfiguracion.Todas);
    }

    [Fact]
    public async Task NombresDelScript_noSeRepitenYElServicioImpideIgualarlos()
    {
        // Los pares que en pantalla se llamaban igual quedan distintos con 20261209_NombresEstados.sql.
        // El servicio no deja volver a juntarlos, ni cambiando solo mayúsculas.
        var (db, e) = await EscenarioAsync();
        var servicio = Servicio(db);
        foreach (var (codigo, nombre) in DelScript) e.Estados[codigo].Nombre = nombre;
        await db.SaveChangesAsync();
        Assert.Equal(DelScript.Count, DelScript.Values.Select(x => x.ToLower()).Distinct().Count());

        var tecnologiaComoFilial = await servicio.RenombrarAsync(
            e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "recibido en filial con incidencia" });
        var retiradoComoDespachado = await servicio.RenombrarAsync(
            e.Estados[EstadoEnvioCodigos.EntregadoATransportacion].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "Entregado a Transportación" });
        var despachadoComoRetirado = await servicio.RenombrarAsync(
            e.Estados[EstadoEnvioCodigos.DespachadoPorTecnologia].EstadoEnvioId,
            new RenombrarEstadoRequest { Nombre = "Entregado a transportación (flujo anterior)" });

        Assert.All(new[] { tecnologiaComoFilial, retiradoComoDespachado, despachadoComoRetirado }, r =>
        {
            Assert.Equal(ErrorType.Validation, r.ErrorType);
            Assert.Equal("Ya hay un estado con ese nombre.", r.Error);
        });
        Assert.Empty(db.CambiosConfiguracion);
    }

    /// <summary>Los pares que el script distingue (ver su cabecera).</summary>
    private static readonly Dictionary<string, string> DelScript = new()
    {
        [EstadoEnvioCodigos.RecibidoEnFilialConIncidencia] = "Recibido en filial con incidencia",
        [EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia] = "Recibido por Tecnología con incidencia",
        [EstadoEnvioCodigos.DespachadoPorTecnologia] = "Entregado a transportación",
        [EstadoEnvioCodigos.EntregadoATransportacion] = "Entregado a transportación (flujo anterior)",
    };

    // ───────────── Apoyo ─────────────

    /// <summary>Nombres como los deja 20261209_NombresEstados.sql para los estados que usan estas pruebas.</summary>
    private static readonly Dictionary<string, string> Nombres = new()
    {
        [EstadoEnvioCodigos.EnFilial] = "En filial",
        [EstadoEnvioCodigos.EntregadoAChofer] = "Entregado a chofer",
        [EstadoEnvioCodigos.RecibidoPorChofer] = "Recibido por chofer",
        [EstadoEnvioCodigos.EnTransito] = "En tránsito",
        [EstadoEnvioCodigos.RecibidoEnFilial] = "Recibido en filial",
    };

    private static Task<int> EquipoDeAsync(SistemaEnviosDbContext db, Envio envio) =>
        db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EquipoId).SingleAsync();

    private static async Task<(SistemaEnviosDbContext Db, EscenarioCustodia E)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        foreach (var (codigo, nombre) in Nombres) e.Estados[codigo].Nombre = nombre;
        await db.SaveChangesAsync();
        return (db, e);
    }

    private static HistorialEstadoEnvio Movimiento(Envio envio, int estadoId, EstadoEnvio? estado = null) => new()
    {
        EnvioId = envio.EnvioId,
        EstadoEnvioId = estadoId,
        EstadoEnvio = estado!,
        UbicacionId = envio.UbicacionOrigenId,
        UsuarioId = Global.UserId!.Value,
        Fecha = DateTime.UtcNow
    };

    private static NombresEstadosService Servicio(SistemaEnviosDbContext db, IUserContext? usuario = null)
    {
        usuario ??= Global;
        return new NombresEstadosService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), TimeProvider.System);
    }
}
