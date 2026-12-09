using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Envios;
using SistemaEnvios.Application.DTOs.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Equipos;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// Asignar a filial es todo o nada, y eso solo lo demuestra el motor real: InMemory ignora las
/// transacciones, así que el primer guardado (cierre de casos, filial asignada, historial de
/// "Quitar de la filial") quedaría escrito aunque el envío fallara después.
///
/// Escribe, así que monta su propia base desechable (como <see cref="ConcurrenciaSqlServerTests"/>)
/// en vez de tocar aquella a la que apunte SISTEMAENVIOS_TEST_SQL.
/// </summary>
public sealed class AsignacionEquiposSqlServerTests : IAsyncLifetime
{
    private static readonly Guid UsuarioId = Guid.Parse("4e9a2c17-8b3d-4f60-a1c5-7d2e9b0f3a68");
    private static string? CadenaBase => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    private readonly string _baseDesechable = $"ADRTrack_Asignacion_{Guid.NewGuid():N}";
    private string _cadena = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(CadenaBase)) return;

        var maestra = new SqlConnectionStringBuilder(CadenaBase) { InitialCatalog = "master" };
        await using (var conexion = new SqlConnection(maestra.ConnectionString))
        {
            await conexion.OpenAsync();
            await using var crear = conexion.CreateCommand();
            crear.CommandText = $"CREATE DATABASE [{_baseDesechable}]";
            await crear.ExecuteNonQueryAsync();
        }

        _cadena = new SqlConnectionStringBuilder(CadenaBase) { InitialCatalog = _baseDesechable }.ConnectionString;

        await using var db = Contexto();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(CadenaBase)) return;

        var maestra = new SqlConnectionStringBuilder(CadenaBase) { InitialCatalog = "master" };
        await using var conexion = new SqlConnection(maestra.ConnectionString);
        await conexion.OpenAsync();
        await using var borrar = conexion.CreateCommand();
        borrar.CommandText =
            $"ALTER DATABASE [{_baseDesechable}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{_baseDesechable}]";
        await borrar.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Dos equipos: el primero se reasigna de Santiago a Puerto Plata (cierra su caso y cambia de
    /// filial en el primer guardado), el segundo trae un ticket que ya abrió otro caso. El envío
    /// no se crea, y lo del primer guardado tiene que deshacerse.
    /// </summary>
    [SkippableFact]
    public async Task Asignar_TicketRepetido_NoAsignaNiCreaEnvio()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        var s = await SembrarAsync();

        Result<EnvioResponse> resultado;
        await using (var db = Contexto())
        {
            resultado = await InventarioDePrueba.Crear(db, FakeUserContext.Global(UsuarioId)).AsignarAsync(
                new AsignarEquiposRequest(s.PuertoPlataId, "La necesita Puerto Plata",
                [
                    new EquipoAAsignar(s.ReasignadoId, "777001"),
                    new EquipoAAsignar(s.LibreId, "777002")
                ]), default);
        }

        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Conflict, resultado.ErrorType);
        Assert.Contains("777002", resultado.Error);

        // Comprobación con un contexto nuevo: lo que de verdad quedó en la base.
        await using var comprobacion = Contexto();
        var asignadas = await comprobacion.Equipos.AsNoTracking()
            .Where(x => x.EquipoId == s.ReasignadoId || x.EquipoId == s.LibreId)
            .ToDictionaryAsync(x => x.EquipoId, x => x.UbicacionAsignadaId);
        Assert.Equal(s.SantiagoId, asignadas[s.ReasignadoId]);
        Assert.Null(asignadas[s.LibreId]);

        Assert.Equal(s.Envios, await comprobacion.Envios.CountAsync());
        Assert.Empty(await comprobacion.ReservasEquipoEnvio.ToListAsync());
        Assert.Empty(await comprobacion.AsignacionesEquipo.ToListAsync());
        Assert.Empty(await comprobacion.PendientesSincronizacionGlpi.ToListAsync());

        var caso = await comprobacion.EnvioEquipos.AsNoTracking().SingleAsync(x => x.EnvioEquipoId == s.CasoAbiertoId);
        Assert.Null(caso.FechaCierreCaso);
        Assert.Null(caso.MotivoCierreCaso);
    }

    private sealed record Semilla(
        int SantiagoId, int PuertoPlataId, int ReasignadoId, int LibreId, int CasoAbiertoId, int Envios);

    private async Task<Semilla> SembrarAsync()
    {
        await using var db = Contexto();
        AlcanceDePrueba.Sembrar(db);

        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "FIL-A", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var puertoPlata = new Ubicacion { Nombre = "Puerto Plata", CodigoCentro = "FIL-B", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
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

        var recibido = await db.EstadosEnvio.FirstAsync(x => x.Codigo == EstadoEnvioCodigos.RecibidoPorTecnologia);
        var enFilial = await db.EstadosEnvio.FirstAsync(x => x.Codigo == EstadoEnvioCodigos.EnFilial);

        // De Santiago, ya devuelto a Tecnología con su caso abierto: se reasigna.
        var reasignado = new Equipo
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId, UbicacionAsignadaId = santiago.UbicacionId,
            Marca = "HP", Modelo = "P1", NumeroSerie = "SN-ASIG-1"
        };
        // Sin filial, en Tecnología.
        var libre = new Equipo
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = tecnologia.UbicacionId,
            Marca = "Dell", Modelo = "L2", NumeroSerie = "SN-ASIG-2"
        };
        // En Santiago: su caso ya usó el ticket 777002.
        var otro = new Equipo
        {
            TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = santiago.UbicacionId, UbicacionAsignadaId = santiago.UbicacionId,
            Marca = "Lenovo", Modelo = "T1", NumeroSerie = "SN-ASIG-3"
        };
        db.Equipos.AddRange(reasignado, libre, otro);

        var ida = new Envio
        {
            NumeroEnvio = "ENV-ASIG-IDA", UbicacionOrigenId = santiago.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = recibido.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId
        };
        var delOtro = new Envio
        {
            NumeroEnvio = "ENV-ASIG-OTRO", UbicacionOrigenId = santiago.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId,
            EstadoEnvioId = enFilial.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId
        };
        db.Envios.AddRange(ida, delOtro);
        await db.SaveChangesAsync();

        var caso = new EnvioEquipo
        {
            EnvioId = ida.EnvioId, EquipoId = reasignado.EquipoId, NumeroTicket = "900",
            UsuarioSolicitanteId = UsuarioId, Observaciones = "Reparación"
        };
        db.EnvioEquipos.AddRange(caso, new EnvioEquipo
        {
            EnvioId = delOtro.EnvioId, EquipoId = otro.EquipoId, NumeroTicket = "777002",
            UsuarioSolicitanteId = UsuarioId, Observaciones = "Otro caso"
        });
        await db.SaveChangesAsync();

        return new Semilla(santiago.UbicacionId, puertoPlata.UbicacionId, reasignado.EquipoId, libre.EquipoId,
            caso.EnvioEquipoId, await db.Envios.CountAsync());
    }

    private SistemaEnviosDbContext Contexto() =>
        // Con reintentos, como en producción (DependencyInjection): con ellos una transacción abierta
        // a mano sin la estrategia de ejecución no se admite.
        new(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer(_cadena, sql => sql.EnableRetryOnFailure(3)).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);
}
