using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Api.Controllers.Estados;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Estados;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Dashboard;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Tiempo objetivo por etapa (diseño §5): cada estado activo puede tener un tiempo de Atención y
/// uno de Atrasado, en horas. El envío se mide desde su última entrada al estado actual, en tiempo
/// laboral si el interruptor está encendido. Vacío = sin semáforo, como hoy.
/// </summary>
public sealed class SemaforoEtapaTests
{
    private static readonly Guid Admin = Guid.Parse("5e5e5e5e-0000-4000-8000-000000000009");
    private static readonly DateTime Ahora = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);

    // ───────────── El cálculo ─────────────

    [Fact]
    public void SinTiempos_sinSemaforo()
    {
        var (semaforo, horas) = SemaforoEtapa.Calcular(Ahora.AddHours(-500), Ahora, null, null, CalendarioDePrueba.DeReloj);

        Assert.Null(semaforo);
        Assert.Equal(500, horas);
    }

    [Fact]
    public void PasaAtencion_ATENCION()
    {
        var antes = SemaforoEtapa.Calcular(Ahora.AddHours(-8).AddMinutes(1), Ahora, 8, 24, CalendarioDePrueba.DeReloj);
        var justo = SemaforoEtapa.Calcular(Ahora.AddHours(-8), Ahora, 8, 24, CalendarioDePrueba.DeReloj);

        Assert.Null(antes.Semaforo);
        Assert.Equal(7, antes.Horas);
        Assert.Equal(SemaforoEtapa.Atencion, justo.Semaforo);
        Assert.Equal("ATENCION", justo.Semaforo);
        Assert.Equal(8, justo.Horas);
    }

    [Fact]
    public void PasaAtrasado_ATRASADO()
    {
        var atrasado = SemaforoEtapa.Calcular(Ahora.AddHours(-30), Ahora, 8, 24, CalendarioDePrueba.DeReloj);
        // Solo con Atrasado: no hay paso por Atención.
        var soloAtrasado = SemaforoEtapa.Calcular(Ahora.AddHours(-10), Ahora, null, 24, CalendarioDePrueba.DeReloj);

        Assert.Equal("ATRASADO", atrasado.Semaforo);
        Assert.Equal(30, atrasado.Horas);
        Assert.Null(soloAtrasado.Semaforo);
    }

    [Fact]
    public void DomingoNoCuenta()
    {
        // Lunes a sábado. Entra el sábado a las 20:00 de RD (domingo 00:00 UTC) y se mira el lunes a
        // las 10:00 de RD: 4 h del sábado + 10 h del lunes = 14 h laborales (38 h de reloj).
        var cal = new CalendarioLaboral(true, 63, new HashSet<DateOnly>());
        var entrada = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);
        var lunes = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc);

        var (semaforo, horas) = SemaforoEtapa.Calcular(entrada, lunes, 12, 24, cal);

        Assert.Equal(14, horas);
        Assert.Equal("ATENCION", semaforo);
    }

    [Fact]
    public void TarjetaYFiltro_coincidenEnElLimite_conDomingoDePorMedio()
    {
        // La etiqueta (Calcular, en memoria) y "Solo atrasados" (FiltroAtrasados, en SQL) son dos
        // cálculos distintos del mismo límite. Si no coinciden, un envío "Atrasado" en su tarjeta
        // no sale en la lista filtrada, o al revés. Se barre la entrada minuto a minuto cerca del
        // límite y cada media hora en los cuatro días anteriores, con y sin calendario laboral.
        // Lunes 14 de diciembre, 10:00 de RD: el límite de 24 h laborales cae el sábado 10:00.
        var lunes = new DateTime(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
        const int estado = 5;
        const int atrasado = 24;
        var etapas = new Dictionary<int, SemaforoEtapa.Etapa> { [estado] = new("EN_TRANSITO", false, 8, atrasado) };

        foreach (var cal in new[] { new CalendarioLaboral(true, 63, new HashSet<DateOnly>()), CalendarioDePrueba.DeReloj })
        {
            var filtro = SemaforoEtapa.FiltroAtrasados(etapas, lunes, cal).Compile();
            var limite = TiempoLaboral.RetrocederHorasLaborales(lunes, atrasado, cal);
            var entradas = Enumerable.Range(-90, 181).Select(m => limite.AddMinutes(m))
                .Concat(Enumerable.Range(0, 4 * 48).Select(i => lunes.AddMinutes(-30 * i)));

            foreach (var entrada in entradas)
            {
                var envio = new Envio
                {
                    EstadoEnvioId = estado,
                    HistorialEstados = [new HistorialEstadoEnvio { EstadoEnvioId = estado, Fecha = entrada }],
                };
                var (semaforo, _) = SemaforoEtapa.Calcular(entrada, lunes, 8, atrasado, cal);
                Assert.True(filtro(envio) == (semaforo == SemaforoEtapa.Atrasado),
                    $"Calendario activo={cal.Activo}, entrada {entrada:u}: tarjeta={semaforo ?? "nada"}, filtro={filtro(envio)}");
            }
        }

        // Y el límite es el esperado: con lunes a sábado, el domingo no cuenta.
        var sabado10Rd = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
        Assert.Equal(sabado10Rd, TiempoLaboral.RetrocederHorasLaborales(lunes, atrasado,
            new CalendarioLaboral(true, 63, new HashSet<DateOnly>())));
    }

    // ───────────── Lista de envíos ─────────────

    [Fact]
    public async Task EstadoFinal_sinSemaforo()
    {
        var (db, e) = await EscenarioAsync();
        var recibido = e.Estados[EstadoEnvioCodigos.RecibidoEnFilial];
        // Aunque la base tuviera tiempos en un estado final (el servicio no lo deja), no se mide.
        recibido.HorasAtencion = 1;
        recibido.HorasAtrasado = 2;
        await db.SaveChangesAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoEnFilial);
        await EntradaAsync(db, envio, recibido, horasAtras: 100);

        var lista = (await EnvioServicio(db).ConsultarAsync(new ConsultarEnviosRequest())).Value!.Items;
        var atrasados = (await EnvioServicio(db).ConsultarAsync(new ConsultarEnviosRequest { SoloAtrasados = true })).Value!;

        var item = lista.Single(x => x.EnvioId == envio.EnvioId);
        Assert.Null(item.Semaforo);
        Assert.Null(item.HorasEnEtapa);
        Assert.Equal(0, atrasados.TotalItems);
        var tiempos = await TiemposServicio(db).CambiarAsync(recibido.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 4, HorasAtrasado = 8 });
        Assert.Equal(ErrorType.Validation, tiempos.ErrorType);
    }

    [Fact]
    public async Task Lista_soloAtrasados()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        var incidencia = e.Estados[EstadoEnvioCodigos.IncidenciaEnTransportacion];
        Assert.True((await TiemposServicio(db).CambiarAsync(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 24 })).IsSuccess);

        var atrasado = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, atrasado, enTransito, horasAtras: 30);
        var enAtencion = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, enAtencion, enTransito, horasAtras: 10);
        var aTiempo = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, aTiempo, enTransito, horasAtras: 1);
        // Volvió a su estado hace poco: cuenta la última entrada, no la primera.
        var volvio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, volvio, enTransito, horasAtras: 50);
        await EntradaAsync(db, volvio, incidencia, horasAtras: 40);
        await EntradaAsync(db, volvio, enTransito, horasAtras: 2);
        // Un estado sin tiempos: nunca está atrasado.
        var sinTiempos = await e.EnvioAsync(EstadoEnvioCodigos.EnFilial);
        await EntradaAsync(db, sinTiempos, e.Estados[EstadoEnvioCodigos.EnFilial], horasAtras: 500);

        var todos = (await EnvioServicio(db).ConsultarAsync(new ConsultarEnviosRequest())).Value!.Items
            .ToDictionary(x => x.EnvioId);
        var solo = (await EnvioServicio(db).ConsultarAsync(new ConsultarEnviosRequest { SoloAtrasados = true })).Value!;

        Assert.Equal([atrasado.EnvioId], solo.Items.Select(x => x.EnvioId));
        Assert.Equal(1, solo.TotalItems);
        Assert.Equal("ATRASADO", solo.Items.First().Semaforo);
        Assert.Equal(30, solo.Items.First().HorasEnEtapa);
        Assert.Equal("ATENCION", todos[enAtencion.EnvioId].Semaforo);
        Assert.Equal(10, todos[enAtencion.EnvioId].HorasEnEtapa);
        Assert.Null(todos[aTiempo.EnvioId].Semaforo);
        Assert.Null(todos[volvio.EnvioId].Semaforo);
        Assert.Equal(2, todos[volvio.EnvioId].HorasEnEtapa);
        Assert.Null(todos[sinTiempos.EnvioId].Semaforo);
        Assert.Equal(500, todos[sinTiempos.EnvioId].HorasEnEtapa);
    }

    // ───────────── Tablero ─────────────

    [Fact]
    public async Task Tablero_cuentaAtrasadosPorEtapa()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        Assert.True((await TiemposServicio(db).CambiarAsync(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 24 })).IsSuccess);
        foreach (var horas in new[] { 30, 48, 10, 1 })
            await EntradaAsync(db, await e.EnvioAsync(EstadoEnvioCodigos.EnTransito), enTransito, horasAtras: horas);
        // Hacia la filial es otra tarjeta: se cuenta aparte.
        await EntradaAsync(db, await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, Domain.Enums.DireccionEnvioEnum.HaciaFilial),
            enTransito, horasAtras: 30);

        var tablero = (await new DashboardService(db, AlcanceDePrueba.Crear(db, Global), Global, SemaforoDePrueba.Crear(db))
            .ObtenerTransportacionAsync()).Value!;

        var haciaTecnologia = tablero.PorEtapa.Single(x =>
            x.Codigo == EstadoEnvioCodigos.EnTransito && x.Direccion == (int)Domain.Enums.DireccionEnvioEnum.HaciaTecnologia);
        Assert.Equal(4, haciaTecnologia.Total);
        Assert.Equal(1, haciaTecnologia.Atencion);
        Assert.Equal(2, haciaTecnologia.Atrasados);
        var haciaFilial = tablero.PorEtapa.Single(x =>
            x.Codigo == EstadoEnvioCodigos.EnTransito && x.Direccion == (int)Domain.Enums.DireccionEnvioEnum.HaciaFilial);
        Assert.Equal(1, haciaFilial.Atrasados);
        Assert.Equal(0, haciaFilial.Atencion);
    }

    // ───────────── Guardar ─────────────

    [Fact]
    public async Task GuardarAtrasadoMenorQueAtencion_400()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        var controlador = new EstadosEnvioController(null!, null!, null!, TiemposServicio(db));

        var menor = Assert.IsAssignableFrom<ObjectResult>(await controlador.CambiarTiempos(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 24, HorasAtrasado = 8 }, default));
        var igual = Assert.IsAssignableFrom<ObjectResult>(await controlador.CambiarTiempos(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 8 }, default));

        Assert.Equal(StatusCodes.Status400BadRequest, menor.StatusCode);
        Assert.Contains("El tiempo de atrasado debe ser mayor que el de atención.", Assert.IsType<ProblemDetails>(menor.Value).Detail);
        Assert.Equal(StatusCodes.Status400BadRequest, igual.StatusCode);
        Assert.Null((await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == enTransito.EstadoEnvioId)).HorasAtencion);
        Assert.Empty(db.CambiosConfiguracion);

        // Bien formado: se guarda con su historial, en la sección nueva.
        Assert.IsType<NoContentResult>(await controlador.CambiarTiempos(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 24 }, default));
        var guardado = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == enTransito.EstadoEnvioId);
        Assert.Equal((8, 24), (guardado.HorasAtencion, guardado.HorasAtrasado));
        var cambios = await db.CambiosConfiguracion.AsNoTracking().OrderBy(x => x.CambioConfiguracionId).ToListAsync();
        Assert.All(cambios, x => Assert.Equal(SeccionesConfiguracion.TiemposEtapa, x.Seccion));
        Assert.Equal(["8 h", "24 h"], cambios.Select(x => x.ValorNuevo));
        Assert.All(cambios, x => Assert.Null(x.ValorAnterior));
        Assert.Contains(SeccionesConfiguracion.TiemposEtapa, SeccionesConfiguracion.Todas);

        // Solo el Global.
        var otro = FakeUserContext.ConRoles(Guid.NewGuid(), "Encargado Transportación", 1, "Encargado Transportación");
        var r = await TiemposServicio(db, otro).CambiarAsync(enTransito.EstadoEnvioId, new CambiarTiemposEtapaRequest());
        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task Tiempos_de1a7000Horas()
    {
        // El mismo tope que el CHECK de la base (CK_EstadosEnvio_TiemposEtapaRango) y la pantalla.
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId;
        var servicio = TiemposServicio(db);

        var pasado = await servicio.CambiarAsync(enTransito, new CambiarTiemposEtapaRequest { HorasAtrasado = 7001 });
        var cero = await servicio.CambiarAsync(enTransito, new CambiarTiemposEtapaRequest { HorasAtencion = 0 });
        var tope = await servicio.CambiarAsync(enTransito, new CambiarTiemposEtapaRequest { HorasAtencion = 1, HorasAtrasado = 7000 });

        Assert.Equal(ErrorType.Validation, pasado.ErrorType);
        Assert.Equal("Los tiempos van de 1 a 7000 horas, o vacíos para no avisar.", pasado.Error);
        Assert.Equal(ErrorType.Validation, cero.ErrorType);
        Assert.True(tope.IsSuccess, tope.Error);
        Assert.Equal(7000, TiemposEtapaService.MaxHoras);
    }

    // ───────────── Tarjetas: Envíos en ruta y Trámite ─────────────

    [Fact]
    public async Task EnRuta_pasadoDeAtrasado_ATRASADO()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        await TiemposAsync(db, enTransito);
        var atrasado = await ConChoferAsync(db, e, horasAtras: 30);
        var aTiempo = await ConChoferAsync(db, e, horasAtras: 1);

        var servicio = new EntregaChoferService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, null!, SemaforoDePrueba.Crear(db));
        var filas = (await servicio.ListarEnRutaAsync()).Value!.ToDictionary(x => x.EnvioId);

        Assert.Equal("ATRASADO", filas[atrasado.EnvioId].Semaforo);
        Assert.Equal(30, filas[atrasado.EnvioId].HorasEnEtapa);
        Assert.Null(filas[aTiempo.EnvioId].Semaforo);
        Assert.Equal(1, filas[aTiempo.EnvioId].HorasEnEtapa);
    }

    [Fact]
    public async Task TramitePendientes_pasadoDeAtrasado_ATRASADO()
    {
        var (db, e) = await EscenarioAsync();
        var enSede = e.Estados[EstadoEnvioCodigos.RecibidoPorTransportacion];
        await TiemposAsync(db, enSede);
        var atrasado = await e.EnvioEnTransportacionAsync();
        await EntradaAsync(db, atrasado, enSede, horasAtras: 30);
        var enAtencion = await e.EnvioEnTransportacionAsync();
        await EntradaAsync(db, enAtencion, enSede, horasAtras: 10);

        var servicio = new TramiteService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global),
            new MaquinaEstados(db), new RegistroCustodia(db), TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
        var r = await servicio.ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var porRecoger = r.Value!.PorRecoger.ToDictionary(x => x.EnvioId);
        Assert.Equal("ATRASADO", porRecoger[atrasado.EnvioId].Semaforo);
        Assert.Equal(30, porRecoger[atrasado.EnvioId].HorasEnEtapa);
        Assert.Equal("ATENCION", porRecoger[enAtencion.EnvioId].Semaforo);
    }

    [Fact]
    public async Task TiemposRecordados_guardarLosOlvida()
    {
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, envio, enTransito, horasAtras: 30);
        // La misma caché para quien lee y quien guarda, como en la API (IMemoryCache compartida).
        var semaforos = SemaforoDePrueba.Crear(db);
        Assert.Null((await semaforos.MedirAsync([envio.EnvioId], default)).GetValueOrDefault(envio.EnvioId)?.Semaforo);

        // Un cambio hecho por fuera del servicio no se ve hasta que vence el minuto…
        enTransito.HorasAtrasado = 24;
        await db.SaveChangesAsync();
        Assert.Null((await semaforos.MedirAsync([envio.EnvioId], default)).GetValueOrDefault(envio.EnvioId)?.Semaforo);

        // …pero guardar desde Configuración lo olvida y vale en la siguiente lectura.
        Assert.True((await TiemposServicio(db, semaforos: semaforos).CambiarAsync(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 20 })).IsSuccess);
        Assert.Equal("ATRASADO", (await semaforos.MedirAsync([envio.EnvioId], default))[envio.EnvioId].Semaforo);
    }

    [Fact]
    public async Task ElSemaforo_mideConElRelojInyectado()
    {
        // La medida, el filtro de atrasados y el conteo del tablero toman la hora del TimeProvider
        // (el de la API es TimeProvider.System), no de DateTime.UtcNow: así se pueden probar.
        var (db, e) = await EscenarioAsync();
        var enTransito = e.Estados[EstadoEnvioCodigos.EnTransito];
        Assert.True((await TiemposServicio(db).CambiarAsync(enTransito.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 24 })).IsSuccess);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, envio, enTransito, horasAtras: 1);
        // Treinta horas después de la entrada, según el reloj de la prueba.
        var reloj = new RelojDePrueba(DateTime.UtcNow.AddHours(29));
        var semaforos = SemaforoDePrueba.Crear(db, reloj: reloj);

        var medida = (await semaforos.MedirAsync([envio.EnvioId], default))[envio.EnvioId];
        var atrasados = await db.Envios.AsNoTracking().Where(await semaforos.FiltroAtrasadosAsync(default)).Select(x => x.EnvioId).ToListAsync();
        var conteo = await semaforos.ContarAsync(db.Envios.AsNoTracking(), default);

        Assert.Equal(("ATRASADO", 30), (medida.Semaforo, medida.Horas));
        Assert.Equal([envio.EnvioId], atrasados);
        Assert.Equal(1, conteo.Values.Sum(x => x.Atrasados));
    }

    [Fact]
    public async Task SinEtapasConTiempos_noMideNada()
    {
        // El día del despliegue ningún estado tiene tiempos: las listas, En ruta y Trámite se
        // consultan cada 30 s y la medida no se mostraría (la etiqueta solo sale con semáforo).
        // No se consulta el historial para nada; con tiempos en un estado, se mide.
        var (db, e) = await EscenarioAsync();
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EntradaAsync(db, envio, e.Estados[EstadoEnvioCodigos.EnTransito], horasAtras: 30);

        var sinTiempos = await SemaforoDePrueba.Crear(db).MedirAsync([envio.EnvioId], default);
        Assert.Empty(sinTiempos);

        Assert.True((await TiemposServicio(db).CambiarAsync(e.Estados[EstadoEnvioCodigos.EnTransito].EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtrasado = 24 })).IsSuccess);
        var conTiempos = await SemaforoDePrueba.Crear(db).MedirAsync([envio.EnvioId], default);
        Assert.Equal("ATRASADO", conTiempos[envio.EnvioId].Semaforo);
    }

    // ───────────── Ayudas ─────────────

    /// <summary>Envío en tránsito con el chofer, que lo confirmó: entró a En tránsito hace tantas horas.</summary>
    private static async Task<Envio> ConChoferAsync(SistemaEnviosDbContext db, EscenarioCustodia e, int horasAtras)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        var transporte = await db.Transportes.SingleAsync(x => x.EnvioId == envio.EnvioId);
        db.AsignacionesChofer.Add(new AsignacionChofer
        {
            EnvioId = envio.EnvioId,
            TransporteId = transporte.TransporteId,
            ChoferInternoId = e.Chofer.ChoferInternoId,
            EstadoOrigenId = e.Estados[EstadoEnvioCodigos.EnFilial].EstadoEnvioId,
            EntregadoPorUsuarioId = Admin,
            TokenQr = Guid.NewGuid(),
            FechaEntrega = DateTime.UtcNow.AddHours(-horasAtras - 1),
            FechaConfirmacion = DateTime.UtcNow.AddHours(-horasAtras - 1),
            Resultado = Domain.Enums.ResultadoAsignacionChoferEnum.Confirmada,
            Activa = true
        });
        await db.SaveChangesAsync();
        await EntradaAsync(db, envio, e.Estados[EstadoEnvioCodigos.EnTransito], horasAtras);
        return envio;
    }

    private static IUserContext Global => FakeUserContext.Global(Admin);

    private static async Task<(SistemaEnviosDbContext Db, EscenarioCustodia E)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        return (db, await EscenarioCustodia.CrearAsync(db));
    }

    /// <summary>Un movimiento del historial: el envío entró a ese estado hace tantas horas.</summary>
    private static async Task EntradaAsync(SistemaEnviosDbContext db, Envio envio, EstadoEnvio estado, int horasAtras)
    {
        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId,
            EstadoEnvioId = estado.EstadoEnvioId,
            UbicacionId = envio.UbicacionOrigenId,
            UsuarioId = Admin,
            Fecha = DateTime.UtcNow.AddHours(-horasAtras).AddMinutes(-1)
        });
        await db.SaveChangesAsync();
    }

    private static TiemposEtapaService TiemposServicio(
        SistemaEnviosDbContext db, IUserContext? usuario = null, SemaforoEtapaService? semaforos = null)
    {
        usuario ??= Global;
        return new TiemposEtapaService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), TimeProvider.System,
            semaforos ?? SemaforoDePrueba.Crear(db));
    }

    /// <summary>Atención 8 h y Atrasado 24 h en el estado.</summary>
    private static async Task TiemposAsync(SistemaEnviosDbContext db, EstadoEnvio estado) =>
        Assert.True((await TiemposServicio(db).CambiarAsync(estado.EstadoEnvioId,
            new CambiarTiemposEtapaRequest { HorasAtencion = 8, HorasAtrasado = 24 })).IsSuccess);

    private static EnvioService EnvioServicio(SistemaEnviosDbContext db)
    {
        var usuario = Global;
        return new EnvioService(
            new GenericRepository<Envio>(db), db, new UnitOfWork(db),
            new CrearEnvioRequestValidator(), new ActualizarEnvioRequestValidator(),
            usuario, AlcanceDePrueba.Crear(db, usuario),
            new CasoEquipoService(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario)),
            ValidadorTicketDePrueba.QueAcepta(), SemaforoDePrueba.Crear(db));
    }
}
