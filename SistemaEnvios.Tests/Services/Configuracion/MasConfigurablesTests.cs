using FluentValidation;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Recepciones;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;
using static SistemaEnvios.Tests.Services.Configuracion.ModuloConfiguracionTests;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Los configurables de 20261202_MasConfigurables.sql: dónde se muestran (secciones Alertas, GLPI,
/// Límites de operación y Notificaciones), su rango, su historial, las reglas que lee cualquier
/// usuario y el largo mínimo de los motivos en los validadores. Que cada uno cambie el
/// comportamiento se prueba junto al servicio que lo usa (salida del chofer, asignación a filial,
/// campana de Trámite, historiales y revalidación de GLPI).
/// </summary>
public sealed class MasConfigurablesTests
{
    // ───────────── Secciones ─────────────

    [Fact]
    public void CadaParametro_EnSuSeccion()
    {
        Assert.Contains(ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia, ParametrosSistemaCodigos.DeAlertas);
        Assert.Contains(ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi, ParametrosSistemaCodigos.DeGlpi);
        Assert.Equal(ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi, ParametrosSistemaCodigos.TiemposGlpi[^1]);
        Assert.Equal(
            [
                ParametrosSistemaCodigos.MaxEnviosPorSalida, ParametrosSistemaCodigos.MaxEquiposPorAsignacion,
                ParametrosSistemaCodigos.MinCaracteresMotivo, ParametrosSistemaCodigos.DiasHistorialPorDefecto
            ],
            ParametrosSistemaCodigos.DeLimites);
        // El intervalo de las pantallas va arriba de la sección, antes del sonido.
        Assert.Equal(
            [ParametrosSistemaCodigos.SegActualizacionPantallas, ParametrosSistemaCodigos.SonidoNotificacionesActivo],
            ParametrosSistemaCodigos.DeNotificaciones);
        Assert.Contains(SeccionesConfiguracion.Limites, SeccionesConfiguracion.Todas);
        Assert.Contains(SeccionesConfiguracion.Notificaciones, SeccionesConfiguracion.Todas);
        // Ninguno en dos secciones a la vez.
        string[][] secciones =
        [
            ParametrosSistemaCodigos.DeAlertas, ParametrosSistemaCodigos.DeGlpi, ParametrosSistemaCodigos.DeCodigosQr,
            ParametrosSistemaCodigos.DeLimites, ParametrosSistemaCodigos.DeNotificaciones, ParametrosSistemaCodigos.DePlanDiario
        ];
        var todos = secciones.SelectMany(x => x).ToList();
        Assert.Equal(todos.Count, todos.Distinct().Count());
    }

    [Fact]
    public void ValoresPorOmision_SonLosDeAntes()
    {
        Assert.Equal(72, ParametrosSistemaPorOmision.HorasAvisoProblemaTecnologia);
        Assert.Equal(15, ParametrosSistemaPorOmision.MaxEnviosPorSalida);
        Assert.Equal(50, ParametrosSistemaPorOmision.MaxEquiposPorAsignacion);
        Assert.Equal(3, ParametrosSistemaPorOmision.MinCaracteresMotivo);
        Assert.Equal(7, ParametrosSistemaPorOmision.DiasHistorialPorDefecto);
        Assert.Equal(1, ParametrosSistemaPorOmision.DiasRevalidacionRechazoGlpi);
        Assert.Equal(1, ParametrosSistemaPorOmision.SonidoNotificacionesActivo);
        Assert.Equal(30, ParametrosSistemaPorOmision.SegActualizacionPantallas);
        Assert.Equal(500, ParametrosSistemaPorOmision.MaxCaracteresMotivo);
    }

    [Fact]
    public async Task ListarLimites_EnSuOrdenConSuUnidad()
    {
        await using var db = await ConTodosAsync();

        var r = await Parametros(db).ListarLimitesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(ParametrosSistemaCodigos.DeLimites, r.Value!.Select(x => x.Codigo));
        Assert.Equal(["envíos", "equipos", "caracteres", "días"], r.Value!.Select(x => x.Unidad));
        Assert.Equal([15, 50, 3, 7], r.Value!.Select(x => x.Valor));
    }

    [Fact]
    public async Task ListarNotificaciones_ElIntervaloYElSonido()
    {
        await using var db = await ConTodosAsync();

        var r = await Parametros(db).ListarNotificacionesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Count);
        var intervalo = r.Value![0];
        Assert.Equal((ParametrosSistemaCodigos.SegActualizacionPantallas, 30, 15, 300, "segundos"),
            (intervalo.Codigo, intervalo.Valor, intervalo.Minimo, intervalo.Maximo, intervalo.Unidad));
        var sonido = r.Value![1];
        Assert.Equal((ParametrosSistemaCodigos.SonidoNotificacionesActivo, 1, 0, 1), (sonido.Codigo, sonido.Valor, sonido.Minimo, sonido.Maximo));
    }

    [Fact]
    public async Task ListarLimitesYNotificaciones_SoloGlobal()
    {
        await using var db = await ConTodosAsync();
        var sinPerfil = new FakeUserContext(null);
        var servicio = new ParametrosSistemaService(db, new UnitOfWork(db), sinPerfil, AlcanceDePrueba.Crear(db, sinPerfil), TimeProvider.System);

        Assert.True((await servicio.ListarLimitesAsync()).IsFailure);
        Assert.True((await servicio.ListarNotificacionesAsync()).IsFailure);
    }

    [Fact]
    public async Task Alertas_IncluyeElAvisoDeProblemaEnTecnologia_YLasOtrasSeccionesNo()
    {
        await using var db = await ConTodosAsync();

        var alertas = (await Parametros(db).ListarAsync()).Value!;

        Assert.Contains(alertas, x => x.Codigo == ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia);
        Assert.DoesNotContain(alertas, x => ParametrosSistemaCodigos.DeLimites.Contains(x.Codigo)
            || ParametrosSistemaCodigos.DeNotificaciones.Contains(x.Codigo)
            || x.Codigo == ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi);
    }

    [Fact]
    public async Task Glpi_IncluyeLaEsperaTrasRechazo_AlFinal()
    {
        await using var db = await ConTodosAsync();
        foreach (var (codigo, valor, unidad, min, max) in new[]
                 {
                     (ParametrosSistemaCodigos.SegEsperaGlpi, 12, "segundos", 3, 18),
                     (ParametrosSistemaCodigos.SegPausaGlpi, 30, "segundos", 10, 600),
                     (ParametrosSistemaCodigos.MinIntervaloRevalidacionGlpi, 30, "minutos", 5, 240)
                 })
            db.ParametrosSistema.Add(new() { Codigo = codigo, Valor = valor, Unidad = unidad, Minimo = min, Maximo = max, Descripcion = codigo });
        await db.SaveChangesAsync();

        var tiempos = (await ModuloConfiguracionTests.Configuracion(db, Global).ObtenerGlpiAsync()).Value!.Tiempos!;

        Assert.Equal(ParametrosSistemaCodigos.TiemposGlpi, tiempos.Select(x => x.Codigo));
        var espera = tiempos[^1];
        Assert.Equal((1, "días", 1, 30), (espera.Valor, espera.Unidad, espera.Minimo, espera.Maximo));
    }

    // ───────────── Rango y edición ─────────────

    [Theory]
    [InlineData(ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia, 0, 169, "El valor debe estar entre 1 y 168 horas.")]
    [InlineData(ParametrosSistemaCodigos.MaxEnviosPorSalida, 0, 31, "El valor debe estar entre 1 y 30 envíos.")]
    [InlineData(ParametrosSistemaCodigos.MaxEquiposPorAsignacion, 0, 201, "El valor debe estar entre 1 y 200 equipos.")]
    [InlineData(ParametrosSistemaCodigos.MinCaracteresMotivo, 2, 101, "El valor debe estar entre 3 y 100 caracteres.")]
    [InlineData(ParametrosSistemaCodigos.DiasHistorialPorDefecto, 0, 93, "El valor debe estar entre 1 y 92 días.")]
    [InlineData(ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi, 0, 31, "El valor debe estar entre 1 y 30 días.")]
    [InlineData(ParametrosSistemaCodigos.SonidoNotificacionesActivo, -1, 2, "El valor debe estar entre 0 y 1 sí/no.")]
    [InlineData(ParametrosSistemaCodigos.SegActualizacionPantallas, 14, 301, "El valor debe estar entre 15 y 300 segundos.")]
    public async Task Actualizar_FueraDeRango_NoCambia(string codigo, int debajo, int encima, string mensaje)
    {
        await using var db = await ConTodosAsync();

        var bajo = await Parametros(db).ActualizarAsync(codigo, new ActualizarParametroRequest { Valor = debajo });
        var alto = await Parametros(db).ActualizarAsync(codigo, new ActualizarParametroRequest { Valor = encima });

        Assert.Equal((ErrorType.Validation, mensaje), (bajo.ErrorType, bajo.Error));
        Assert.Equal((ErrorType.Validation, mensaje), (alto.ErrorType, alto.Error));
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Theory]
    [InlineData(ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia, 168)]
    [InlineData(ParametrosSistemaCodigos.MaxEnviosPorSalida, 30)]
    [InlineData(ParametrosSistemaCodigos.MaxEquiposPorAsignacion, 200)]
    [InlineData(ParametrosSistemaCodigos.MinCaracteresMotivo, 100)]
    [InlineData(ParametrosSistemaCodigos.DiasHistorialPorDefecto, 1)]
    [InlineData(ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi, 30)]
    [InlineData(ParametrosSistemaCodigos.SonidoNotificacionesActivo, 0)]
    [InlineData(ParametrosSistemaCodigos.SegActualizacionPantallas, 15)]
    [InlineData(ParametrosSistemaCodigos.SegActualizacionPantallas, 300)]
    public async Task Actualizar_EnElBorde_GuardaConHistorial(string codigo, int valor)
    {
        await using var db = await ConTodosAsync();

        var r = await Parametros(db).ActualizarAsync(codigo, new ActualizarParametroRequest { Valor = valor });

        Assert.True(r.IsSuccess, r.Error);
        var h = Assert.Single(db.ParametrosSistemaHistorial);
        Assert.Equal((codigo, ParametrosDePrueba.MasConfigurables[codigo].Valor, valor), (h.Codigo, h.ValorAnterior, h.ValorNuevo));
    }

    [Fact]
    public async Task Actualizar_SoloGlobal()
    {
        await using var db = await ConTodosAsync();
        var sinPerfil = new FakeUserContext(Guid.NewGuid());
        var servicio = new ParametrosSistemaService(db, new UnitOfWork(db), sinPerfil, AlcanceDePrueba.Crear(db, sinPerfil), TimeProvider.System);

        var r = await servicio.ActualizarAsync(ParametrosSistemaCodigos.MinCaracteresMotivo, new ActualizarParametroRequest { Valor = 10 });

        Assert.True(r.IsFailure);
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    // ───────────── Historial ─────────────

    [Fact]
    public async Task Historial_LimitesYNotificacionesEnSuSeccion_ElSonidoSeLeeEncendidoApagado()
    {
        await using var db = await ConTodosAsync();
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.MinCaracteresMotivo,
            new ActualizarParametroRequest { Valor = 10 })).IsSuccess);
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.SonidoNotificacionesActivo,
            new ActualizarParametroRequest { Valor = 0 })).IsSuccess);
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia,
            new ActualizarParametroRequest { Valor = 24 })).IsSuccess);
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi,
            new ActualizarParametroRequest { Valor = 3 })).IsSuccess);

        async Task<IReadOnlyCollection<CambioConfiguracionResponse>> De(string seccion) =>
            (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest { Seccion = seccion })).Value!.Items;

        var limite = Assert.Single(await De(SeccionesConfiguracion.Limites));
        Assert.Equal(("3 caracteres", "10 caracteres"), (limite.ValorAnterior, limite.ValorNuevo));
        var sonido = Assert.Single(await De(SeccionesConfiguracion.Notificaciones));
        Assert.Equal(("Sonido de las notificaciones nuevas", "Encendido", "Apagado"), (sonido.Elemento, sonido.ValorAnterior, sonido.ValorNuevo));
        Assert.Equal("24 horas", Assert.Single(await De(SeccionesConfiguracion.Alertas)).ValorNuevo);
        Assert.Equal("3 días", Assert.Single(await De(SeccionesConfiguracion.Glpi)).ValorNuevo);
    }

    // ───────────── Plan del día (interruptor) ─────────────

    [Fact]
    public async Task PlanDiario_SeListaEnSuSeccion()
    {
        await using var db = await ConTodosAsync();

        var r = await Parametros(db).ListarPlanDiarioAsync();

        Assert.True(r.IsSuccess, r.Error);
        var plan = Assert.Single(r.Value!);
        Assert.Equal((ParametrosSistemaCodigos.PlanDiarioRequerido, 0, 0, 1, "sí/no"),
            (plan.Codigo, plan.Valor, plan.Minimo, plan.Maximo, plan.Unidad));
        Assert.Equal([ParametrosSistemaCodigos.PlanDiarioRequerido], ParametrosSistemaCodigos.DePlanDiario);
        Assert.Contains(SeccionesConfiguracion.PlanDiario, SeccionesConfiguracion.Todas);
        Assert.Equal(0, ParametrosSistemaPorOmision.PlanDiarioRequerido);
    }

    [Fact]
    public async Task PlanDiario_SoloGlobal()
    {
        await using var db = await ConTodosAsync();
        var sinPerfil = new FakeUserContext(Guid.NewGuid());
        var servicio = new ParametrosSistemaService(db, new UnitOfWork(db), sinPerfil, AlcanceDePrueba.Crear(db, sinPerfil), TimeProvider.System);

        Assert.True((await servicio.ListarPlanDiarioAsync()).IsFailure);
        Assert.True((await servicio.ActualizarAsync(ParametrosSistemaCodigos.PlanDiarioRequerido,
            new ActualizarParametroRequest { Valor = 1 })).IsFailure);
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Fact]
    public async Task PlanDiario_SeEnciendeYApaga()
    {
        await using var db = await ConTodosAsync();

        var encender = await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.PlanDiarioRequerido,
            new ActualizarParametroRequest { Valor = 1 });
        var apagar = await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.PlanDiarioRequerido,
            new ActualizarParametroRequest { Valor = 0 });

        Assert.True(encender.IsSuccess, encender.Error);
        Assert.True(apagar.IsSuccess, apagar.Error);
        var historial = db.ParametrosSistemaHistorial.OrderBy(x => x.ParametroSistemaHistorialId).ToList();
        Assert.Equal([(0, 1), (1, 0)], historial.Select(x => (x.ValorAnterior, x.ValorNuevo)));
        Assert.All(historial, x => Assert.Equal(ParametrosSistemaCodigos.PlanDiarioRequerido, x.Codigo));
    }

    [Fact]
    public async Task PlanDiario_Valor2_Rechazado()
    {
        await using var db = await ConTodosAsync();

        var r = await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.PlanDiarioRequerido,
            new ActualizarParametroRequest { Valor = 2 });

        Assert.Equal((ErrorType.Validation, "El valor debe estar entre 0 y 1 sí/no."), (r.ErrorType, r.Error));
        Assert.Empty(db.ParametrosSistemaHistorial);
    }

    [Fact]
    public async Task Historial_PlanDiario_EnSuSeccionComoInterruptor()
    {
        await using var db = await ConTodosAsync();
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.PlanDiarioRequerido,
            new ActualizarParametroRequest { Valor = 1 })).IsSuccess);

        var pagina = (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(
            new ConsultarHistorialConfiguracionRequest { Seccion = SeccionesConfiguracion.PlanDiario })).Value!;

        var fila = Assert.Single(pagina.Items);
        Assert.Equal(("PLAN_DIARIO", "Plan del día obligatorio", "Apagado", "Encendido"),
            (fila.Seccion, fila.Elemento, fila.ValorAnterior, fila.ValorNuevo));
    }

    [Fact]
    public async Task Reglas_PlanDiarioRequerido_SinFila_EsFalse()
    {
        await using var db = EscenarioCustodiaContexto();

        var r = await new ReglasOperacion(db).ObtenerAsync();

        Assert.False(r.PlanDiarioRequerido);
    }

    [Fact]
    public async Task Reglas_PlanDiarioRequerido_ConValor1_EsTrue()
    {
        await using var db = await ConTodosAsync();
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.PlanDiarioRequerido, 1);

        var r = await new ReglasOperacion(db).ObtenerAsync();

        Assert.True(r.PlanDiarioRequerido);
    }

    [Fact]
    public async Task PlanDiario_NoAparecePorAlertas()
    {
        await using var db = await ConTodosAsync();

        var alertas = (await Parametros(db).ListarAsync()).Value!;

        Assert.DoesNotContain(alertas, x => x.Codigo == ParametrosSistemaCodigos.PlanDiarioRequerido);
    }

    // ───────────── Reglas para la interfaz ─────────────

    [Fact]
    public async Task Reglas_SinLosParametros_LosValoresDeSiempre()
    {
        await using var db = EscenarioCustodiaContexto();

        var r = await new ReglasOperacion(db).ObtenerAsync();

        Assert.Equal(new ReglasOperacionResponse(3, 15, 50, true, 7), r);
        Assert.Equal(3, await new ReglasOperacion(db).MinCaracteresMotivoAsync());
    }

    [Fact]
    public async Task Reglas_ConLosParametros_LosValoresVigentes()
    {
        await using var db = await ConTodosAsync();
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MinCaracteresMotivo, 12);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MaxEnviosPorSalida, 20);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MaxEquiposPorAsignacion, 120);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.SonidoNotificacionesActivo, 0);
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto, 30);

        var r = await new ReglasOperacion(db).ObtenerAsync();

        Assert.Equal(new ReglasOperacionResponse(12, 20, 120, false, 30), r);
    }

    [Fact]
    public async Task Reglas_incluyenSegActualizacionPantallas()
    {
        // Sin el parámetro (código nuevo sin el script): los 30 s de siempre.
        await using (var sinParametro = EscenarioCustodiaContexto())
            Assert.Equal(30, (await new ReglasOperacion(sinParametro).ObtenerAsync()).SegActualizacionPantallas);

        await using var db = await ConTodosAsync();
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.SegActualizacionPantallas, 45);

        Assert.Equal(45, (await new ReglasOperacion(db).ObtenerAsync()).SegActualizacionPantallas);
    }

    [Fact]
    public async Task Historial_ElIntervaloDePantallasEnNotificaciones()
    {
        await using var db = await ConTodosAsync();
        Assert.True((await Parametros(db).ActualizarAsync(ParametrosSistemaCodigos.SegActualizacionPantallas,
            new ActualizarParametroRequest { Valor = 60 })).IsSuccess);

        var historial = (await ModuloConfiguracionTests.Configuracion(db, Global).ListarHistorialAsync(
            new ConsultarHistorialConfiguracionRequest { Seccion = SeccionesConfiguracion.Notificaciones })).Value!.Items;

        var cambio = Assert.Single(historial);
        Assert.Equal(("30 segundos", "60 segundos"), (cambio.ValorAnterior, cambio.ValorNuevo));
    }

    [Fact]
    public async Task Reglas_ElMinimoSeLeeUnaVezPorPeticion()
    {
        await using var db = await ConTodosAsync();
        var reglas = new ReglasOperacion(db);
        Assert.Equal(3, await reglas.MinCaracteresMotivoAsync());

        // Un cambio a mitad de la petición no parte el lote en dos reglas; la siguiente petición lo ve.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MinCaracteresMotivo, 8);

        Assert.Equal(3, await reglas.MinCaracteresMotivoAsync());
        Assert.Equal(8, await new ReglasOperacion(db).MinCaracteresMotivoAsync());
    }

    // ───────────── Largo mínimo de motivos y comentarios ─────────────

    public static TheoryData<string> Validadores => ["recibir-tramite", "recibir-sede", "crear-recepcion", "recoger"];

    [Theory]
    [MemberData(nameof(Validadores))]
    public async Task Motivo_UsaElMinimoVigente_YLoDiceEnElMensaje(string cual)
    {
        var reglas = new ReglasFijas(10);

        var corto = await ValidarAsync(cual, new string('a', 9), reglas);
        var justo = await ValidarAsync(cual, "  " + new string('a', 10) + "  ", reglas);

        var error = Assert.Single(corto.Errors);
        Assert.Contains("entre 10 y 500 caracteres", error.ErrorMessage);
        Assert.True(justo.IsValid, string.Join(" ", justo.Errors));
    }

    [Theory]
    [MemberData(nameof(Validadores))]
    public async Task Motivo_SinReglas_ElMinimoDeSiempre_YElMaximoFijo(string cual)
    {
        var dos = await ValidarAsync(cual, "ab", null);
        var tres = await ValidarAsync(cual, "abc", null);
        var largo = await ValidarAsync(cual, new string('a', 501), new ReglasFijas(3));

        Assert.Contains("entre 3 y 500 caracteres", Assert.Single(dos.Errors).ErrorMessage);
        Assert.True(tres.IsValid);
        Assert.False(largo.IsValid);
    }

    // ───────────── Apoyo ─────────────

    private static async Task<FluentValidation.Results.ValidationResult> ValidarAsync(string cual, string texto, IReglasOperacion? reglas) =>
        cual switch
        {
            "recibir-tramite" => await new RecibirDeTramiteRequestValidator(reglas).ValidateAsync(new RecibirDeTramiteRequest
            {
                Envios = [Envio()], Via = ViaRecepcionTramiteEnum.SinQr, Motivo = texto
            }),
            "recibir-sede" => await new RecibirEnSedeRequestValidator(reglas).ValidateAsync(new RecibirEnSedeRequest
            {
                Envios = [Envio()], Via = ViaRecepcionSedeEnum.EnNombreDelChofer, Motivo = texto
            }),
            "crear-recepcion" => await new CrearRecepcionRequestValidator(reglas).ValidateAsync(new CrearRecepcionRequest
            {
                EnvioId = 1, MotivoSinTramite = texto
            }),
            "recoger" => await new RecogerRequestValidator(reglas).ValidateAsync(new RecogerRequest
            {
                Envios = [new RecogerEnvioRequest { EnvioId = 1, Equipos = [Equipo(1, texto)] }]
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(cual))
        };

    private static RecogerEnvioRequest Envio() =>
        new() { EnvioId = 1, Equipos = [new EquipoRecogidoRequest { EnvioEquipoId = 1, Resultado = ResultadoRecogidaEquipoEnum.Recibido }] };

    private static EquipoRecogidoRequest Equipo(int id, string comentario) =>
        new() { EnvioEquipoId = id, Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = comentario };

    private sealed class ReglasFijas(int minimo) : IReglasOperacion
    {
        public Task<int> MinCaracteresMotivoAsync(CancellationToken ct = default) => Task.FromResult(minimo);

        public Task<ReglasOperacionResponse> ObtenerAsync(CancellationToken ct = default) =>
            Task.FromResult(new ReglasOperacionResponse(minimo, 15, 50, true, 7));
    }

    private static SistemaEnviosDbContext EscenarioCustodiaContexto() => EscenarioCustodia.CrearContexto();

    /// <summary>El contexto de Configuración con los siete parámetros nuevos en su valor inicial.</summary>
    private static async Task<SistemaEnviosDbContext> ConTodosAsync()
    {
        var db = await ContextoAsync();
        await ParametrosDePrueba.SembrarMasConfigurablesAsync(db);
        return db;
    }

    private static ParametrosSistemaService Parametros(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global), TimeProvider.System);
}
