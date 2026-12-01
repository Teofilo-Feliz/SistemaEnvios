using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;

namespace SistemaEnvios.Tests.Services.Equipos;

/// <summary>
/// Asignar a filial: Tecnología asigna los equipos y crea el envío que los lleva. El todo-o-nada
/// real (la transacción) se prueba contra SQL Server en
/// <c>Integracion/AsignacionEquiposSqlServerTests</c>; aquí, las reglas.
/// </summary>
public sealed class AsignacionAFilialTests
{
    private static readonly Guid UsuarioId = Guid.Parse("7c1e4b90-2d3a-4f58-b6e7-0a9d8c3f5e12");
    private const int FilialSantiago = 41;
    private const int FilialPuertoPlata = 42;

    [Fact]
    public async Task Asignar_SinFilial_AsignaCreaEnvioHaciaFilialYRegistra()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var santiago = await FilialAsync(db, FilialSantiago);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555001")]), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var envioId = resultado.Value!.EnvioId;

        var guardado = await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == libre.EquipoId);
        Assert.Equal(santiago.UbicacionId, guardado.UbicacionAsignadaId);

        var envio = await db.Envios.AsNoTracking().SingleAsync(x => x.EnvioId == envioId);
        Assert.Equal(DireccionEnvioEnum.HaciaFilial, envio.Direccion);
        Assert.Equal(santiago.UbicacionId, envio.UbicacionDestinoId);
        Assert.Equal(libre.UbicacionActualId, envio.UbicacionOrigenId);

        var apertura = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioId == envioId);
        Assert.Equal(libre.EquipoId, apertura.EquipoId);
        Assert.Equal("555001", apertura.NumeroTicket);
        Assert.Null(apertura.EnvioEquipoOrigenId);
        Assert.Null(apertura.FechaCierreCaso);
        Assert.True(await db.ReservasEquipoEnvio.AnyAsync(x => x.EquipoId == libre.EquipoId && x.EnvioId == envioId));

        var historial = Assert.Single(await db.AsignacionesEquipo.ToListAsync());
        Assert.Equal(AccionInventarioEnum.Asignacion, historial.Accion);
        Assert.Equal(libre.EquipoId, historial.EquipoId);
        Assert.Null(historial.UbicacionAnteriorId);
        Assert.Equal(santiago.UbicacionId, historial.UbicacionNuevaId);
        Assert.Equal(envioId, historial.EnvioId);
        Assert.Equal(UsuarioId, historial.UsuarioId);

        var pendiente = Assert.Single(await db.PendientesSincronizacionGlpi.ToListAsync());
        Assert.Equal(AccionInventarioEnum.Asignacion, pendiente.Operacion);
        Assert.Equal(libre.EquipoId, pendiente.EquipoId);
        Assert.Equal(EstadoSincronizacionGlpiEnum.Pendiente, pendiente.Estado);
    }

    [Fact]
    public async Task Asignar_ConOtraFilialSinMotivo_Validation()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, _) = await EnTecnologiaConCasoAsync(db);
        var puertoPlata = await FilialAsync(db, FilialPuertoPlata);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(puertoPlata.UbicacionId, "  ", [new EquipoAAsignar(equipo.EquipoId, "555002")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
        Assert.Contains("motivo", resultado.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(db.AsignacionesEquipo);
        Assert.Empty(db.ReservasEquipoEnvio);
    }

    [Fact]
    public async Task Asignar_Reasignacion_CierraCasoAnteriorYAbreNuevo()
    {
        await using var db = await SembrarAsync();
        var (equipo, santiago, aperturaAnterior) = await EnTecnologiaConCasoAsync(db);
        var puertoPlata = await FilialAsync(db, FilialPuertoPlata);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(puertoPlata.UbicacionId, "La necesita Puerto Plata",
                [new EquipoAAsignar(equipo.EquipoId, "555003")]), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        var envioId = resultado.Value!.EnvioId;

        var anterior = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == aperturaAnterior.EnvioEquipoId);
        Assert.NotNull(anterior.FechaCierreCaso);
        Assert.Equal("Quitado de la filial: Se reasigna a otra filial", anterior.MotivoCierreCaso);

        var nueva = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioId == envioId);
        Assert.Null(nueva.EnvioEquipoOrigenId);
        Assert.Equal("555003", nueva.NumeroTicket);
        Assert.Null(nueva.FechaCierreCaso);

        Assert.Equal(puertoPlata.UbicacionId,
            (await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == equipo.EquipoId)).UbicacionAsignadaId);

        var historial = await db.AsignacionesEquipo.AsNoTracking()
            .OrderBy(x => x.AsignacionEquipoId).ToListAsync();
        Assert.Equal(2, historial.Count);
        Assert.Equal(AccionInventarioEnum.QuitarDeFilial, historial[0].Accion);
        Assert.Equal(santiago.UbicacionId, historial[0].UbicacionAnteriorId);
        Assert.Null(historial[0].UbicacionNuevaId);
        Assert.StartsWith("Se reasigna a otra filial", historial[0].Motivo);
        Assert.Equal(AccionInventarioEnum.Asignacion, historial[1].Accion);
        Assert.Equal(puertoPlata.UbicacionId, historial[1].UbicacionNuevaId);
        Assert.Equal(envioId, historial[1].EnvioId);
        Assert.Equal("La necesita Puerto Plata", historial[1].Motivo);

        Assert.Equal(
            new[] { AccionInventarioEnum.QuitarDeFilial, AccionInventarioEnum.Asignacion },
            (await db.PendientesSincronizacionGlpi.AsNoTracking()
                .OrderBy(x => x.PendienteSincronizacionGlpiId).ToListAsync()).Select(x => x.Operacion));
    }

    [Fact]
    public async Task Asignar_AEsaMismaFilial_CreaEnvioSinHistorialDeAsignacion()
    {
        await using var db = await SembrarAsync();
        var (equipo, santiago, aperturaAnterior) = await EnTecnologiaConCasoAsync(db);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(equipo.EquipoId, "555004")]), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        // Vuelve a su filial: el caso sigue y el envío lo continúa con su ticket.
        var detalle = await db.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioId == resultado.Value!.EnvioId);
        Assert.Equal(aperturaAnterior.EnvioEquipoId, detalle.EnvioEquipoOrigenId);
        Assert.Equal("900", detalle.NumeroTicket);
        Assert.Empty(db.AsignacionesEquipo);
        Assert.Empty(db.PendientesSincronizacionGlpi);
    }

    [Fact]
    public async Task Asignar_EquipoYaReservado_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var santiago = await FilialAsync(db, FilialSantiago);
        var servicio = Servicio(db);
        Assert.True((await servicio.AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555005")]), default)).IsSuccess);

        // Otra persona de Tecnología lo intenta asignar de nuevo: ya está apartado en el primer envío.
        var resultado = await servicio.AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555006")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("reservado en el envío", resultado.Error);
        Assert.Single(db.Envios.Where(x => x.Direccion == DireccionEnvioEnum.HaciaFilial));
        Assert.Single(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task Asignar_DadoDeBaja_Conflict()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        libre.EstadoInventario = EstadoInventarioEquipoEnum.DadoDeBaja;
        libre.FechaBaja = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var santiago = await FilialAsync(db, FilialSantiago);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555007")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("descartado", resultado.Error);
        Assert.Empty(db.ReservasEquipoEnvio);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task Asignar_DestinoNoEsFilial_Validation()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var tecnologia = await db.Ubicaciones.FirstAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia);

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(tecnologia.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555008")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
        Assert.Null((await db.Equipos.AsNoTracking().SingleAsync(x => x.EquipoId == libre.EquipoId)).UbicacionAsignadaId);
        Assert.Empty(db.AsignacionesEquipo);
    }

    [Fact]
    public async Task Asignar_EquiposRepetidos_Validation()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var santiago = await FilialAsync(db, FilialSantiago);

        var resultado = await Servicio(db).AsignarAsync(new AsignarEquiposRequest(santiago.UbicacionId, null,
            [new EquipoAAsignar(libre.EquipoId, "555009"), new EquipoAAsignar(libre.EquipoId, "555010")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.ErrorType);
    }

    [Fact]
    public async Task Asignar_UsaElMaximoConfigurado()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var santiago = await FilialAsync(db, FilialSantiago);
        // Configuración → Límites de operación: 1 equipo por asignación.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MaxEquiposPorAsignacion, 1);

        var dos = await Servicio(db).AsignarAsync(new AsignarEquiposRequest(santiago.UbicacionId, null,
            [new EquipoAAsignar(libre.EquipoId, "555012"), new EquipoAAsignar(libre.EquipoId + 1, "555013")]), default);
        Assert.Equal((ErrorType.Validation, "Indique entre 1 y 1 equipos."), (dos.ErrorType, dos.Error));

        var uno = await Servicio(db).AsignarAsync(new AsignarEquiposRequest(santiago.UbicacionId, null,
            [new EquipoAAsignar(libre.EquipoId, "555014")]), default);
        Assert.True(uno.IsSuccess, uno.Error);
    }

    [Fact]
    public async Task Asignar_SinElParametro_ElMaximoDeSiempre()
    {
        await using var db = await SembrarAsync();
        var santiago = await FilialAsync(db, FilialSantiago);

        var r = await Servicio(db).AsignarAsync(new AsignarEquiposRequest(santiago.UbicacionId, null,
            [.. Enumerable.Range(1, 51).Select(i => new EquipoAAsignar(i, $"5560{i:00}"))]), default);

        Assert.Equal((ErrorType.Validation, "Indique entre 1 y 50 equipos."), (r.ErrorType, r.Error));
    }
    [Fact]
    public async Task Asignar_PerfilFilial_Forbidden()
    {
        await using var db = await SembrarAsync();
        var libre = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        var santiago = await FilialAsync(db, FilialSantiago);

        var resultado = await InventarioDePrueba.Crear(db, Filial()).AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(libre.EquipoId, "555011")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resultado.ErrorType);
        Assert.Empty(db.AsignacionesEquipo);
    }

    // Las dos siguientes simulan "otro usuario cambia el equipo después de que este lo leyera":
    // el contexto del servicio guarda la copia vieja (seguida) y el cambio entra por otro contexto
    // sobre la misma base. Las decisiones tienen que salir de lo que se lee dentro de la
    // transacción, no de esa copia.

    [Fact]
    public async Task Asignar_DadoDeBajaPorOtroTrasLeerlo_Conflict()
    {
        var baseDatos = Guid.NewGuid().ToString();
        await using var db = await SembrarAsync(baseDatos);
        var visto = await db.Equipos.FirstAsync(x => x.NumeroSerie == "SN-TEC");
        Assert.Equal(EstadoInventarioEquipoEnum.Activo, visto.EstadoInventario);
        var santiago = await FilialAsync(db, FilialSantiago);

        await using (var otro = Contexto(baseDatos))
        {
            var equipo = await otro.Equipos.SingleAsync(x => x.EquipoId == visto.EquipoId);
            equipo.EstadoInventario = EstadoInventarioEquipoEnum.DadoDeBaja;
            equipo.FechaBaja = DateTime.UtcNow;
            await otro.SaveChangesAsync();
        }

        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(santiago.UbicacionId, null, [new EquipoAAsignar(visto.EquipoId, "555012")]), default);

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("descartado", resultado.Error);
        await using var comprobacion = Contexto(baseDatos);
        Assert.Empty(comprobacion.Envios.Where(x => x.Direccion == DireccionEnvioEnum.HaciaFilial));
        Assert.Empty(comprobacion.AsignacionesEquipo);
        Assert.Null((await comprobacion.Equipos.SingleAsync(x => x.EquipoId == visto.EquipoId)).UbicacionAsignadaId);
    }

    [Fact]
    public async Task Asignar_QuitadoDeSuFilialPorOtroTrasLeerlo_NoEsReasignacion()
    {
        var baseDatos = Guid.NewGuid().ToString();
        await using var db = await SembrarAsync(baseDatos);
        var (visto, _, apertura) = await EnTecnologiaConCasoAsync(db);
        Assert.NotNull(visto.UbicacionAsignadaId);
        var puertoPlata = await FilialAsync(db, FilialPuertoPlata);

        // Otro lo quita de Santiago (y cierra su caso) mientras tanto.
        await using (var otro = Contexto(baseDatos))
        {
            (await otro.Equipos.SingleAsync(x => x.EquipoId == visto.EquipoId)).UbicacionAsignadaId = null;
            var caso = await otro.EnvioEquipos.SingleAsync(x => x.EnvioEquipoId == apertura.EnvioEquipoId);
            caso.FechaCierreCaso = DateTime.UtcNow;
            caso.MotivoCierreCaso = "Quitado de la filial: Retenido en Tecnología";
            await otro.SaveChangesAsync();
        }

        // Sin motivo: ya no es una reasignación.
        var resultado = await Servicio(db).AsignarAsync(
            new AsignarEquiposRequest(puertoPlata.UbicacionId, null, [new EquipoAAsignar(visto.EquipoId, "555013")]), default);

        Assert.True(resultado.IsSuccess, resultado.Error);
        await using var comprobacion = Contexto(baseDatos);
        var historial = Assert.Single(await comprobacion.AsignacionesEquipo.ToListAsync());
        Assert.Equal(AccionInventarioEnum.Asignacion, historial.Accion);
        Assert.Null(historial.UbicacionAnteriorId);
        Assert.Equal(AccionInventarioEnum.Asignacion, Assert.Single(await comprobacion.PendientesSincronizacionGlpi.ToListAsync()).Operacion);
        Assert.Equal("Quitado de la filial: Retenido en Tecnología",
            (await comprobacion.EnvioEquipos.SingleAsync(x => x.EnvioEquipoId == apertura.EnvioEquipoId)).MotivoCierreCaso);
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(UsuarioId, null, FilialSantiago, "Administrador de Filial");

    private static InventarioEquipoService Servicio(SistemaEnviosDbContext db) =>
        InventarioDePrueba.Crear(db, FakeUserContext.Global(UsuarioId));

    private static Task<Ubicacion> FilialAsync(SistemaEnviosDbContext db, int filialExternaId) =>
        db.Ubicaciones.FirstAsync(x => x.FilialExternaId == filialExternaId);

    /// <summary>
    /// Un equipo de Santiago que la filial mandó a Tecnología y ya se recibió: está en Tecnología,
    /// sigue asignado a Santiago y su caso (ticket 900) sigue abierto.
    /// </summary>
    private static async Task<(Equipo Equipo, Ubicacion Santiago, EnvioEquipo Apertura)> EnTecnologiaConCasoAsync(SistemaEnviosDbContext db)
    {
        var santiago = await FilialAsync(db, FilialSantiago);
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

    private static SistemaEnviosDbContext Contexto(string baseDatos) =>
        new(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(baseDatos)
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static async Task<SistemaEnviosDbContext> SembrarAsync(string? baseDatos = null)
    {
        var db = Contexto(baseDatos ?? Guid.NewGuid().ToString());

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "FIL-A", FilialExternaId = FilialSantiago, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var puertoPlata = new Ubicacion { Nombre = "Puerto Plata", CodigoCentro = "FIL-B", FilialExternaId = FilialPuertoPlata, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(santiago, puertoPlata, tecnologia, tipo);
        foreach (var codigo in new[]
                 {
                     EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EnPreparacionTecnologia,
                     EstadoEnvioCodigos.RecibidoPorTecnologia
                 })
            db.EstadosEnvio.Add(new EstadoEnvio { Codigo = codigo, Nombre = codigo, Activo = true });
        await db.SaveChangesAsync();

        db.Equipos.Add(new Equipo
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId,
            Marca = "Dell", Modelo = "L2", NumeroSerie = "SN-TEC", CodigoActivo = "20000200"
        });
        await db.SaveChangesAsync();
        return db;
    }
}
