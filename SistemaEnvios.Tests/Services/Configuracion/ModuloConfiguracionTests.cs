using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Incidencias;
using SistemaEnvios.Application.DTOs.Integraciones;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Integraciones;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Application.Validators.Incidencias;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Incidencias;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Services.Configuracion;

/// <summary>
/// Módulo de Configuración: solo el perfil Global escribe, todo cambio deja historial y nada de lo
/// que se apaga traba lo que ya está en curso.
/// </summary>
public sealed class ModuloConfiguracionTests
{
    internal static readonly Guid Admin = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000001");
    private static readonly Guid Transportista = Guid.Parse("9a9a9a9a-0000-4000-8000-000000000002");

    internal static IUserContext Global => FakeUserContext.Global(Admin);

    private static IUserContext DeTransportacion =>
        FakeUserContext.ConRoles(Transportista, "Encargado Transportación", 1, "Encargado Transportación");

    // ───────────── Acceso ─────────────

    [Fact]
    public async Task SoloElGlobal_PuedeApagarGlpi()
    {
        await using var db = await ContextoAsync();

        var r = await Configuracion(db, DeTransportacion).CambiarGlpiAsync(false);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.True((await Configuracion(db, Global).ObtenerGlpiAsync()).Value!.Activa);
    }

    [Fact]
    public async Task SoloElGlobal_PuedeCambiarLosTiempos()
    {
        await using var db = await ContextoAsync();
        var servicio = new ParametrosSistemaService(db, new UnitOfWork(db), DeTransportacion,
            AlcanceDePrueba.Crear(db, DeTransportacion), TimeProvider.System);

        var r = await servicio.ActualizarAsync(ParametrosSistemaCodigos.MinAlertaEscaneo, new ActualizarParametroRequest { Valor = 30 });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task LaListaDeTiempos_NoIncluyeElInterruptorDeGlpi()
    {
        await using var db = await ContextoAsync();
        var servicio = new ParametrosSistemaService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global), TimeProvider.System);

        var r = await servicio.ListarAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.DoesNotContain(r.Value!, x => x.Codigo == ParametrosSistemaCodigos.GlpiValidacionActiva);
        // Ni los vencimientos de los códigos: tienen su sección (Códigos QR).
        Assert.DoesNotContain(r.Value!, x => ParametrosSistemaCodigos.DeCodigosQr.Contains(x.Codigo));
        Assert.Equal(5, r.Value!.Count);
    }

    // ───────────── GLPI ─────────────

    [Fact]
    public async Task ApagarGlpi_DejaHistorialYElAvisoDiceDesdeCuandoYQuien()
    {
        await using var db = await ContextoAsync();
        db.UsuariosReferencia.Add(new UsuarioReferencia { UsuarioExternoId = Admin, NombreCompleto = "Ana Pérez", Activo = true, Origen = "AUTHMANAGER" });
        await db.SaveChangesAsync();

        var r = await Configuracion(db, Global).CambiarGlpiAsync(false);

        Assert.True(r.IsSuccess, r.Error);
        var estado = (await Configuracion(db, DeTransportacion).ObtenerGlpiAsync()).Value!;
        Assert.False(estado.Activa);
        Assert.NotNull(estado.Desde);
        Assert.Equal("Ana Pérez", estado.CambiadoPor);
        var historial = (await Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest
        {
            Seccion = SeccionesConfiguracion.Glpi
        })).Value!;
        var cambio = Assert.Single(historial.Items);
        Assert.Equal(("Encendida", "Apagada", "Ana Pérez"), (cambio.ValorAnterior, cambio.ValorNuevo, cambio.Usuario));
    }

    [Fact]
    public async Task GlpiApagada_ElEquipoEntraSinConsultarYQuedaMarcado()
    {
        await using var db = await ContextoAsync();
        await ApagarGlpiAsync(db);
        var (envio, equipo) = await EnvioEnFilialAsync(db);

        // Un validador que rechaza todo: si se consultara, el equipo no entraría.
        var r = await EnvioEquipos(db, ValidadorTicketDePrueba.QueRechaza()).AgregarAsync(new AgregarEquipoEnvioRequest
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "123456", Observaciones = "Pantalla rota"
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.True((await db.EnvioEquipos.SingleAsync()).TicketSinValidar);
    }

    [Fact]
    public async Task GlpiEncendida_ElEquipoSeValidaYNoQuedaMarcado()
    {
        await using var db = await ContextoAsync();
        var (envio, equipo) = await EnvioEnFilialAsync(db);

        var r = await EnvioEquipos(db, ValidadorTicketDePrueba.QueAcepta()).AgregarAsync(new AgregarEquipoEnvioRequest
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "123456", Observaciones = "Pantalla rota"
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.False((await db.EnvioEquipos.SingleAsync()).TicketSinValidar);
    }

    /// <summary>
    /// Encendida pero sin respuesta de GLPI: el equipo entra (política de no bloquear) y queda
    /// marcado, igual que con la validación apagada. Antes entraba como si GLPI lo hubiera visto.
    /// </summary>
    [Fact]
    public async Task GlpiEncendidaSinResponder_ElEquipoEntraMarcado()
    {
        await using var db = await ContextoAsync();
        var (envio, equipo) = await EnvioEnFilialAsync(db);

        var r = await EnvioEquipos(db, ValidadorTicketDePrueba.QueNoResponde()).AgregarAsync(new AgregarEquipoEnvioRequest
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "123456", Observaciones = "Pantalla rota"
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.True((await db.EnvioEquipos.SingleAsync()).TicketSinValidar);
    }

    /// <summary>
    /// Editar la fila con GLPI sin responder no puede darla por validada. Antes le quitaba la
    /// marca y le ponía fecha y usuario de validación sin que nadie hubiera consultado nada.
    /// </summary>
    [Fact]
    public async Task EditarConGlpiSinResponder_NoQuitaLaMarca()
    {
        await using var db = await ContextoAsync();
        var (_, fila) = await EquipoEnEnvioAsync(db, sinValidar: true, ticket: "777");

        var r = await EnvioEquipos(db, ValidadorTicketDePrueba.QueNoResponde()).ActualizarAsync(new ActualizarEnvioEquipoRequest
        {
            EnvioEquipoId = fila.EnvioEquipoId, NumeroTicket = "777", Observaciones = "Nota corregida"
        });

        Assert.True(r.IsSuccess, r.Error);
        var guardada = await db.EnvioEquipos.SingleAsync();
        Assert.True(guardada.TicketSinValidar);
        Assert.Null(guardada.FechaValidacionTicket);
    }

    [Fact]
    public async Task CambiarElTicketConGlpiSinResponder_LoDejaMarcado()
    {
        await using var db = await ContextoAsync();
        var (_, fila) = await EquipoEnEnvioAsync(db, sinValidar: false, ticket: "777");

        var r = await EnvioEquipos(db, ValidadorTicketDePrueba.QueNoResponde()).ActualizarAsync(new ActualizarEnvioEquipoRequest
        {
            EnvioEquipoId = fila.EnvioEquipoId, NumeroTicket = "888", Observaciones = "Ticket corregido"
        });

        Assert.True(r.IsSuccess, r.Error);
        var guardada = await db.EnvioEquipos.SingleAsync();
        Assert.Equal("888", guardada.NumeroTicket);
        Assert.True(guardada.TicketSinValidar);
    }

    [Fact]
    public async Task Revalidar_ConGlpiApagada_NoSePuede()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");
        await ApagarGlpiAsync(db);

        var r = await Configuracion(db, Global).RevalidarTicketAsync(fila.EnvioEquipoId);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task Revalidar_TicketValido_QuitaLaMarcaYDiceQuienYCuando()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");

        var r = await Configuracion(db, Global, new GlpiFijo(new TicketGlpi(true, [new ItemDeTicketGlpi("Computer", 1)], 2)))
            .RevalidarTicketAsync(fila.EnvioEquipoId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Validado);
        var guardada = await db.EnvioEquipos.SingleAsync();
        Assert.False(guardada.TicketSinValidar);
        Assert.Equal(Admin, guardada.UsuarioValidacionTicketId);
        Assert.NotNull(guardada.FechaValidacionTicket);
        Assert.Single(db.CambiosConfiguracion, x => x.Seccion == SeccionesConfiguracion.Glpi);
    }

    [Fact]
    public async Task Revalidar_TicketConVariosEquipos_MantieneLaMarcaConElMotivo()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");
        var dos = new TicketGlpi(true, [new ItemDeTicketGlpi("Computer", 1), new ItemDeTicketGlpi("Monitor", 2)], 2);

        var r = await Configuracion(db, Global, new GlpiFijo(dos)).RevalidarTicketAsync(fila.EnvioEquipoId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Validado);
        var guardada = await db.EnvioEquipos.SingleAsync();
        Assert.True(guardada.TicketSinValidar);
        Assert.Contains("2 equipos", guardada.MotivoRechazoTicket);
    }

    [Fact]
    public async Task Revalidar_GlpiNoResponde_LaMarcaSeQuedaComoEstaba()
    {
        await using var db = await ContextoAsync();
        var fila = await EquipoSinValidarAsync(db, "555");

        var r = await Configuracion(db, Global, new GlpiFijo(null)).RevalidarTodosAsync();

        Assert.Equal(ErrorType.ExternalService, r.ErrorType);
        var guardada = await db.EnvioEquipos.SingleAsync();
        Assert.True(guardada.TicketSinValidar);
        Assert.Null(guardada.MotivoRechazoTicket);
    }

    // ───────────── Transporte privado ─────────────

    [Fact]
    public async Task TransportePrivado_TransportacionNoLoPuedeCambiarDesdeSuCatalogo()
    {
        await using var db = await ContextoAsync();
        var privado = await PrivadoAsync(db);

        var r = await new CatalogoTransporteService(db, new UnitOfWork(db), DeTransportacion, AlcanceDePrueba.Crear(db, DeTransportacion),
                new VinculoChoferService(db, new UnitOfWork(db), DeTransportacion, TimeProvider.System,
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<VinculoChoferService>.Instance))
            .CambiarTipoActivoAsync(privado.TipoTransporteId, false);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
        Assert.True((await db.TiposTransporte.SingleAsync()).Activo);
    }

    [Fact]
    public async Task TransportePrivado_ElGlobalLoApagaYQuedaEnElHistorial()
    {
        await using var db = await ContextoAsync();
        await PrivadoAsync(db);

        var r = await Configuracion(db, Global).CambiarTransportePrivadoAsync(false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False((await db.TiposTransporte.SingleAsync()).Activo);
        var cambio = await db.CambiosConfiguracion.SingleAsync();
        Assert.Equal((SeccionesConfiguracion.TransportePrivado, "Activo", "Inactivo"), (cambio.Seccion, cambio.ValorAnterior, cambio.ValorNuevo));
    }

    // ───────────── Tipos de incidencia ─────────────

    [Fact]
    public async Task TipoIncidencia_SeCreaConCodigoSacadoDelNombre()
    {
        await using var db = await ContextoAsync();

        var r = await TiposIncidencia(db, Global).CrearAsync(new CrearTipoIncidenciaRequest
        {
            Nombre = "Robo del vehículo", Ambito = AmbitosIncidencia.Tramo
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("ROBO_DEL_VEHICULO", r.Value);
        var tipo = await db.TiposIncidencia.SingleAsync(x => x.Codigo == "ROBO_DEL_VEHICULO");
        Assert.True(tipo.Activo);
        Assert.False(tipo.Sistema);
        Assert.Single(db.CambiosConfiguracion);
    }

    [Fact]
    public async Task TipoIncidencia_NoSeRepiteElNombre()
    {
        await using var db = await ContextoAsync();

        var r = await TiposIncidencia(db, Global).CrearAsync(new CrearTipoIncidenciaRequest
        {
            Codigo = "OTRO_ACCIDENTE", Nombre = "Accidente", Ambito = AmbitosIncidencia.Tramo
        });

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task TipoIncidencia_SoloElGlobalLoCrea()
    {
        await using var db = await ContextoAsync();

        var r = await TiposIncidencia(db, DeTransportacion).CrearAsync(new CrearTipoIncidenciaRequest
        {
            Nombre = "Robo", Ambito = AmbitosIncidencia.Tramo
        });

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    [Fact]
    public async Task TipoIncidencia_NoSeDesactivaElUltimoActivoDeSuAmbito()
    {
        await using var db = await ContextoAsync();
        var servicio = TiposIncidencia(db, Global);
        // Ámbito EQUIPO: DANO, INCOMPLETO y FALTANTE. Se apagan dos; el último no se deja.
        Assert.True((await servicio.CambiarActivoAsync(TiposIncidenciaCodigo.Dano, false)).IsSuccess);
        Assert.True((await servicio.CambiarActivoAsync(TiposIncidenciaCodigo.Incompleto, false)).IsSuccess);

        var r = await servicio.CambiarActivoAsync(TiposIncidenciaCodigo.Faltante, false);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
    }

    [Fact]
    public async Task TipoIncidencia_InactivoNoSeAceptaEnLasNuevas()
    {
        await using var db = await ContextoAsync();
        Assert.True((await TiposIncidencia(db, Global).CambiarActivoAsync(TiposIncidenciaCodigo.Dano, false)).IsSuccess);
        var (envio, fila) = await EquipoEnEnvioAsync(db);

        var r = await Incidencias(db).RegistrarAsync(new CrearIncidenciaRequest
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = fila.EnvioEquipoId, Tipo = TiposIncidenciaCodigo.Dano, Descripcion = "Golpe"
        });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task IncidenciaDeUnEquipo_ExigeUnTipoPorEquipo()
    {
        await using var db = await ContextoAsync();
        var (envio, fila) = await EquipoEnEnvioAsync(db);
        var servicio = Incidencias(db);

        var sinTipo = await servicio.RegistrarAsync(new CrearIncidenciaRequest
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = fila.EnvioEquipoId, Descripcion = "Golpe"
        });
        var delTramo = await servicio.RegistrarAsync(new CrearIncidenciaRequest
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = fila.EnvioEquipoId, Tipo = TiposIncidenciaCodigo.Averia, Descripcion = "Golpe"
        });
        var bien = await servicio.RegistrarAsync(new CrearIncidenciaRequest
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = fila.EnvioEquipoId, Tipo = "dano", Descripcion = "Golpe"
        });
        var general = await servicio.RegistrarAsync(new CrearIncidenciaRequest
        {
            EnvioId = envio.EnvioId, Descripcion = "Nota general sin tipo"
        });

        Assert.Equal(ErrorType.Validation, sinTipo.ErrorType);
        Assert.Equal(ErrorType.Validation, delTramo.ErrorType);
        Assert.True(bien.IsSuccess, bien.Error);
        Assert.True(general.IsSuccess, general.Error);
        Assert.Equal(TiposIncidenciaCodigo.Dano, (await db.Incidencias.FindAsync(bien.Value))!.Tipo);
    }

    // ───────────── Historial ─────────────

    [Fact]
    public async Task Historial_JuntaLasSeccionesDeMasNuevoAMasViejo()
    {
        await using var db = await ContextoAsync();
        await PrivadoAsync(db);
        Assert.True((await Configuracion(db, Global).CambiarGlpiAsync(false)).IsSuccess);
        Assert.True((await Configuracion(db, Global).CambiarTransportePrivadoAsync(false)).IsSuccess);
        Assert.True((await TiposIncidencia(db, Global).RenombrarAsync(TiposIncidenciaCodigo.Otro,
            new ActualizarTipoIncidenciaRequest { Nombre = "Otro motivo" })).IsSuccess);

        var todas = (await Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest())).Value!;
        var soloTipos = (await Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest
        {
            Seccion = SeccionesConfiguracion.TiposIncidencia
        })).Value!;

        Assert.Equal(3, todas.TotalItems);
        Assert.Equal(todas.Items.OrderByDescending(x => x.Fecha).Select(x => x.Seccion), todas.Items.Select(x => x.Seccion));
        var renombre = Assert.Single(soloTipos.Items);
        Assert.Equal(("Otro", "Otro motivo"), (renombre.ValorAnterior, renombre.ValorNuevo));
    }

    [Fact]
    public async Task Historial_LosCodigosQrVanEnSuSeccion_NoEnAlertas()
    {
        await using var db = await ContextoAsync();
        var parametros = new ParametrosSistemaService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global), TimeProvider.System);
        Assert.True((await parametros.ActualizarAsync(ParametrosSistemaCodigos.MinVencimientoCodigoSede,
            new ActualizarParametroRequest { Valor = 90 })).IsSuccess);
        Assert.True((await parametros.ActualizarAsync(ParametrosSistemaCodigos.MinAlertaEscaneo,
            new ActualizarParametroRequest { Valor = 30 })).IsSuccess);

        var qr = (await Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest
        {
            Seccion = SeccionesConfiguracion.CodigosQr
        })).Value!;
        var alertas = (await Configuracion(db, Global).ListarHistorialAsync(new ConsultarHistorialConfiguracionRequest
        {
            Seccion = SeccionesConfiguracion.Alertas
        })).Value!;

        var cambio = Assert.Single(qr.Items);
        Assert.Equal((SeccionesConfiguracion.CodigosQr, "1440 minutos", "90 minutos"), (cambio.Seccion, cambio.ValorAnterior, cambio.ValorNuevo));
        Assert.Equal(SeccionesConfiguracion.Alertas, Assert.Single(alertas.Items).Seccion);
    }

    // ───────────── Apoyo ─────────────

    /// <summary>Alias corto de las constantes del dominio (el espacio de nombres choca con el servicio).</summary>
    private static class TiposIncidenciaCodigo
    {
        public const string Averia = Domain.Constants.TiposIncidencia.Averia;
        public const string Faltante = Domain.Constants.TiposIncidencia.Faltante;
        public const string Dano = Domain.Constants.TiposIncidencia.Dano;
        public const string Incompleto = Domain.Constants.TiposIncidencia.Incompleto;
        public const string Otro = Domain.Constants.TiposIncidencia.Otro;
    }

    internal static async Task<SistemaEnviosDbContext> ContextoAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        await ParametrosSistemaServiceTests.SembrarAsync(db);
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.GlpiValidacionActiva, Valor = 1, Unidad = "interruptor",
            Minimo = 0, Maximo = 1, Descripcion = "Validación de tickets con GLPI"
        });
        EscenarioCustodia.SembrarTiposIncidencia(db);
        await db.SaveChangesAsync();
        return db;
    }

    internal static async Task ApagarGlpiAsync(SistemaEnviosDbContext db) =>
        Assert.True((await Configuracion(db, Global).CambiarGlpiAsync(false)).IsSuccess);

    internal static ConfiguracionService Configuracion(SistemaEnviosDbContext db, IUserContext usuario, IGlpiClient? glpi = null) =>
        new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), glpi ?? new GlpiFijo(null), TimeProvider.System);

    private static TipoIncidenciaService TiposIncidencia(SistemaEnviosDbContext db, IUserContext usuario) =>
        new(db, new UnitOfWork(db), usuario, AlcanceDePrueba.Crear(db, usuario), TimeProvider.System);

    private static IncidenciaService Incidencias(SistemaEnviosDbContext db) =>
        new(db, new UnitOfWork(db), new CrearIncidenciaRequestValidator(), Global, AlcanceDePrueba.Crear(db, Global));

    private static EnvioEquipoService EnvioEquipos(SistemaEnviosDbContext db, IValidadorTicketGlpi validador) =>
        new(new EnvioEquipoRepository(db), new UnitOfWork(db),
            new AgregarEquipoEnvioRequestValidator(), new ActualizarEnvioEquipoRequestValidator(),
            db, Global, AlcanceDePrueba.Crear(db, Global),
            new CasoEquipoService(db, new UnitOfWork(db), Global, AlcanceDePrueba.Crear(db, Global)),
            validador);

    private static async Task<TipoTransporte> PrivadoAsync(SistemaEnviosDbContext db)
    {
        var privado = new TipoTransporte
        {
            Codigo = TiposTransporteCodigos.Privado, Nombre = "Privado",
            Estrategia = EstrategiaTransporteEnum.EntregaDirectaTecnologia, Activo = true
        };
        db.TiposTransporte.Add(privado);
        await db.SaveChangesAsync();
        return privado;
    }

    private static async Task<(Envio Envio, Equipo Equipo)> EnvioEnFilialAsync(SistemaEnviosDbContext db)
    {
        var estado = new EstadoEnvio { Codigo = EstadoEnvioCodigos.EnFilial, Nombre = "En filial", Activo = true };
        var filial = new Ubicacion { Nombre = "Filial", CodigoCentro = "FIL", Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(estado, filial, tipo);
        await db.SaveChangesAsync();
        var equipo = new Equipo { Marca = "Dell", Modelo = "Latitude", NumeroSerie = "SN-1", TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = filial.UbicacionId, UbicacionAsignadaId = filial.UbicacionId };
        var envio = new Envio
        {
            NumeroEnvio = "ENV-1", UbicacionOrigenId = filial.UbicacionId, UbicacionDestinoId = filial.UbicacionId + 1,
            EstadoEnvioId = estado.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = Admin
        };
        db.AddRange(equipo, envio);
        await db.SaveChangesAsync();
        return (envio, equipo);
    }

    internal static async Task<(Envio Envio, EnvioEquipo Fila)> EquipoEnEnvioAsync(SistemaEnviosDbContext db, bool sinValidar = false, string ticket = "777")
    {
        var (envio, equipo) = await EnvioEnFilialAsync(db);
        var fila = new EnvioEquipo
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = ticket,
            UsuarioSolicitanteId = Admin, Observaciones = "Equipo", TicketSinValidar = sinValidar
        };
        db.EnvioEquipos.Add(fila);
        await db.SaveChangesAsync();
        return (envio, fila);
    }

    internal static async Task<EnvioEquipo> EquipoSinValidarAsync(SistemaEnviosDbContext db, string ticket) =>
        (await EquipoEnEnvioAsync(db, sinValidar: true, ticket: ticket)).Fila;

    /// <summary>GLPI que responde siempre lo mismo; con null, no responde (caído).</summary>
    internal sealed class GlpiFijo(TicketGlpi? ticket) : IGlpiClient
    {
        /// <summary>Cuántas veces se le preguntó por un ticket.</summary>
        public int Consultas { get; private set; }

        public Task<Result<TicketGlpi>> ObtenerTicketAsync(int ticketId, CancellationToken ct = default)
        {
            Consultas++;
            return Task.FromResult(ticket is null
                ? Result<TicketGlpi>.Failure("GLPI no responde.", ErrorType.ExternalService)
                : Result<TicketGlpi>.Success(ticket));
        }

        public Task<Result<EquipoGlpi?>> ObtenerEquipoAsync(string itemType, int id, CancellationToken ct = default) =>
            Task.FromResult(Result<EquipoGlpi?>.Success(null));
    }
}
