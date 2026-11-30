using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Equipos;

/// <summary>
/// Quitar de la filial y Descartar: solo Tecnología, solo con el equipo físicamente en
/// Tecnología, con motivo de la lista fijada, cerrando el caso abierto y dejando historial y
/// pendiente para GLPI.
/// </summary>
public sealed class DescarteYRetiroTests
{
    private static readonly Guid UsuarioId = Guid.Parse("3b0f6a2e-91d4-4c7a-8e15-6d2c9f0b7a43");
    private const int FilialSantiago = 41;

    [Fact]
    public async Task QuitarDeFilial_EnTecnologia_QuedaSinFilialCierraCasoYRegistra()
    {
        await using var db = await SembrarAsync();
        var (equipo, santiago, apertura) = await EnTecnologiaConCasoAsync(db);

        var resultado = await Servicio(db, Tecnologia()).QuitarDeFilialAsync(
            equipo.EquipoId, new RetirarEquipoRequest("Retenido en Tecnología", null), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var guardado = await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == equipo.EquipoId);
        Assert.Null(guardado.UbicacionAsignadaId);
        Assert.Equal(EstadoInventarioEquipoEnum.Activo, guardado.EstadoInventario);

        var caso = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == apertura.EnvioEquipoId);
        Assert.NotNull(caso.FechaCierreCaso);
        Assert.Equal("Quitado de la filial: Retenido en Tecnología", caso.MotivoCierreCaso);

        var historial = Assert.Single(await db.AsignacionesEquipo.ToListAsync());
        Assert.Equal(AccionInventarioEnum.QuitarDeFilial, historial.Accion);
        Assert.Equal(santiago.UbicacionId, historial.UbicacionAnteriorId);
        Assert.Null(historial.UbicacionNuevaId);
        Assert.Equal("Retenido en Tecnología", historial.Motivo);
        Assert.Equal(UsuarioId, historial.UsuarioId);

        var pendiente = Assert.Single(await db.PendientesSincronizacionGlpi.ToListAsync());
        Assert.Equal(AccionInventarioEnum.QuitarDeFilial, pendiente.Operacion);
        Assert.Equal(equipo.EquipoId, pendiente.EquipoId);
    }

    [Fact]
    public async Task QuitarDeFilial_SinFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");

        var resultado = await Servicio(db, Tecnologia()).QuitarDeFilialAsync(
            libre.EquipoId, new RetirarEquipoRequest("Retenido en Tecnología", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Equal("El equipo no está asignado a ninguna filial.", resultado.Error);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task QuitarDeFilial_EnFilial_Conflict()
    {
        await using var db = await SembrarAsync();
        var enSuFilial = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-SANTIAGO");

        var resultado = await Servicio(db, Tecnologia()).QuitarDeFilialAsync(
            enSuFilial.EquipoId, new RetirarEquipoRequest("Retenido en Tecnología", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("en la filial Santiago", resultado.Error);
        Assert.NotNull((await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == enSuFilial.EquipoId)).UbicacionAsignadaId);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task QuitarDeFilial_MotivoFueraDeLista_Validation()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, _) = await EnTecnologiaConCasoAsync(db);

        var resultado = await Servicio(db, Tecnologia()).QuitarDeFilialAsync(
            equipo.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task QuitarDeFilial_PerfilFilial_Forbidden()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, _) = await EnTecnologiaConCasoAsync(db);

        var resultado = await Servicio(db, Filial()).QuitarDeFilialAsync(
            equipo.EquipoId, new RetirarEquipoRequest("Retenido en Tecnología", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task DarDeBaja_EnTecnologia_MarcaBajaSinFilialYRegistra()
    {
        await using var db = await SembrarAsync();
        var (equipo, santiago, apertura) = await EnTecnologiaConCasoAsync(db);

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            equipo.EquipoId, new RetirarEquipoRequest("Dañado sin reparación", "Placa quemada"), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var guardado = await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == equipo.EquipoId);
        Assert.Equal(EstadoInventarioEquipoEnum.DadoDeBaja, guardado.EstadoInventario);
        Assert.Null(guardado.UbicacionAsignadaId);
        Assert.NotNull(guardado.FechaBaja);
        Assert.Equal(UsuarioId, guardado.UsuarioBajaId);

        var caso = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == apertura.EnvioEquipoId);
        Assert.NotNull(caso.FechaCierreCaso);
        Assert.StartsWith("Descartado: Dañado sin reparación", caso.MotivoCierreCaso);

        var historial = Assert.Single(await db.AsignacionesEquipo.ToListAsync());
        Assert.Equal(AccionInventarioEnum.Baja, historial.Accion);
        Assert.Equal(santiago.UbicacionId, historial.UbicacionAnteriorId);
        Assert.Null(historial.UbicacionNuevaId);
        Assert.Equal("Dañado sin reparación: Placa quemada", historial.Motivo);

        var pendiente = Assert.Single(await db.PendientesSincronizacionGlpi.ToListAsync());
        Assert.Equal(AccionInventarioEnum.Baja, pendiente.Operacion);
    }

    [Fact]
    public async Task DarDeBaja_SinFilial_EnTecnologia_Funciona()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var historial = Assert.Single(await db.AsignacionesEquipo.ToListAsync());
        Assert.Null(historial.UbicacionAnteriorId);
    }

    [Fact]
    public async Task DarDeBaja_YaDadoDeBaja_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        // Baja de la carga inicial: sin usuario.
        libre.EstadoInventario = EstadoInventarioEquipoEnum.DadoDeBaja;
        libre.FechaBaja = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task DarDeBaja_EnCamino_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        // Su ubicación guardada aún dice Tecnología, pero va con el chofer hacia Santiago.
        await ReservarAsync(db, libre, EstadoEnvioCodigos.EnTransito, "ENV-CAMINO");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("en camino", resultado.Error);
        Assert.Contains("Santiago", resultado.Error);
        Assert.Contains("20000200", resultado.Error);
        Assert.Equal(EstadoInventarioEquipoEnum.Activo,
            (await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == libre.EquipoId)).EstadoInventario);
    }

    [Fact]
    public async Task DarDeBaja_ReservadoEnPreparacion_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        await ReservarAsync(db, libre, EstadoEnvioCodigos.EnPreparacionTecnologia, "ENV-PREP");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("reservado en el envío ENV-PREP", resultado.Error);
    }

    [Fact]
    public async Task DarDeBaja_EnTransportacion_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        await ReservarAsync(db, libre, EstadoEnvioCodigos.RecibidoPorTransportacion, "ENV-TRANS");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Contains("en Transportación", resultado.Error);
    }

    [Fact]
    public async Task DarDeBaja_MotivoFueraDeLista_Validation()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Retenido en Tecnología", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
    }

    [Fact]
    public async Task DarDeBaja_OtroSinDetalle_Validation()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");

        var resultado = await Servicio(db, Tecnologia()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Otro", "  "), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
    }

    [Fact]
    public async Task DarDeBaja_PerfilFilial_Forbidden()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");

        var resultado = await Servicio(db, Filial()).DarDeBajaAsync(
            libre.EquipoId, new RetirarEquipoRequest("Obsoleto", null), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
    }

    [Fact]
    public async Task ListarAsignaciones_DevuelveHistorialConNombres()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, _) = await EnTecnologiaConCasoAsync(db);
        db.UsuariosReferencia.Add(new UsuarioReferencia { UsuarioExternoId = UsuarioId, NombreCompleto = "Ana Pérez", Activo = true });
        await db.SaveChangesAsync();
        var servicio = Servicio(db, Tecnologia());
        Assert.True((await servicio.QuitarDeFilialAsync(
            equipo.EquipoId, new RetirarEquipoRequest("Reemplazado por otro equipo", null), default)).IsSuccess);

        var resultado = await servicio.ListarAsignacionesAsync(equipo.EquipoId, new ParametrosPaginaSimple(), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var fila = Assert.Single(resultado.Value!.Items);
        Assert.Equal(AccionInventarioEnum.QuitarDeFilial, fila.Accion);
        Assert.Equal("Santiago", fila.Anterior);
        Assert.Null(fila.Nueva);
        Assert.Equal("Reemplazado por otro equipo", fila.Motivo);
        Assert.Equal("Ana Pérez", fila.Usuario);
    }

    [Fact]
    public async Task PresenciaEnTecnologia_Expresion_SoloLosQueEstanFisicamente()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var (conCaso, _, _) = await EnTecnologiaConCasoAsync(db);

        var ids = await db.Equipos.Where(PresenciaEnTecnologia.Expresion(db)).Select(x => x.EquipoId).ToListAsync();

        Assert.Equal(new[] { libre.EquipoId, conCaso.EquipoId }.OrderBy(x => x), ids.OrderBy(x => x));
    }

    private static IUserContext Tecnologia() => FakeUserContext.Global(UsuarioId);

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(UsuarioId, null, FilialSantiago, "Administrador de Filial");

    private static InventarioEquipoService Servicio(SistemaEnviosDbContext db, IUserContext usuario) =>
        InventarioDePrueba.Crear(db, usuario);

    /// <summary>
    /// Un equipo de Santiago que la filial mandó a Tecnología y ya se recibió: está en Tecnología,
    /// sigue asignado a Santiago y su caso sigue abierto.
    /// </summary>
    private static async Task<(Equipo Equipo, Ubicacion Santiago, EnvioEquipo Apertura)> EnTecnologiaConCasoAsync(SistemaEnviosDbContext db)
    {
        var santiago = await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialSantiago);
        var tecnologia = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia);
        var recibido = await db.EstadosEnvio.FirstAsync(x => x.Codigo == EstadoEnvioCodigos.RecibidoPorTecnologia);
        var equipo = new Equipo
        {
            TipoEquipoId = db.TiposEquipo.First().TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId,
            UbicacionAsignadaId = santiago.UbicacionId, Marca = "HP", Modelo = "P1", NumeroSerie = "SN-DEVUELTO", CodigoActivo = "30000300"
        };
        db.Equipos.Add(equipo);
        var envio = new Envio
        {
            NumeroEnvio = "ENV-IDA", UbicacionOrigenId = santiago.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = recibido.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        var apertura = new EnvioEquipo
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "900",
            UsuarioSolicitanteId = UsuarioId, Observaciones = "Reparación"
        };
        db.EnvioEquipos.Add(apertura);
        await db.SaveChangesAsync();
        return (equipo, santiago, apertura);
    }

    private static async Task ReservarAsync(SistemaEnviosDbContext db, Equipo equipo, string codigoEstado, string numero)
    {
        var santiago = await db.Ubicaciones.FirstAsync(x => x.FilialExternaId == FilialSantiago);
        var estado = await db.EstadosEnvio.FirstAsync(x => x.Codigo == codigoEstado);
        var envio = new Envio
        {
            NumeroEnvio = numero, UbicacionOrigenId = equipo.UbicacionActualId, UbicacionDestinoId = santiago.UbicacionId,
            EstadoEnvioId = estado.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaFilial, UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.Add(envio);
        await db.SaveChangesAsync();
        db.ReservasEquipoEnvio.Add(new ReservaEquipoEnvio
        {
            EquipoId = equipo.EquipoId, EnvioId = envio.EnvioId, FechaReserva = DateTime.UtcNow, UsuarioId = UsuarioId
        });
        await db.SaveChangesAsync();
    }

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "FIL-A", FilialExternaId = FilialSantiago, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(santiago, tecnologia, tipo);
        foreach (var codigo in new[]
                 {
                     EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.EnPreparacionTecnologia,
                     EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologia
                 })
            db.EstadosEnvio.Add(new EstadoEnvio { Codigo = codigo, Nombre = codigo, Activo = true });
        await db.SaveChangesAsync();

        db.Equipos.AddRange(
            new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = santiago.UbicacionId, UbicacionAsignadaId = santiago.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-SANTIAGO" },
            new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId, Marca = "Dell", Modelo = "L2", NumeroSerie = "SN-TEC", CodigoActivo = "20000200" });
        await db.SaveChangesAsync();
        return db;
    }
}
