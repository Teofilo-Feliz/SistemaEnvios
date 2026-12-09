using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Tests.Services.Custodia;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// QR de un solo uso: dos personas de Transportación (o de Tecnología) escanean el mismo QR a la vez. Gana una; la
/// otra recibe "Ya lo está recibiendo {nombre}.". Solo lo demuestra el motor real: InMemory no
/// aplica la RowVersion de AsignacionesChofer (o de TrasladosTramite), que es lo que hace chocar la segunda toma.
///
/// Escribe, así que monta su propia base desechable (como <see cref="ConcurrenciaSqlServerTests"/>)
/// en vez de tocar aquella a la que apunte SISTEMAENVIOS_TEST_SQL.
/// </summary>
public sealed class TomaQrSqlServerTests : IAsyncLifetime
{
    private static readonly DatosDispositivo Celular = new("10.9.9.9", "Chrome Android", null, null);
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(30);
    private static string? CadenaBase => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");
    private static int _ticket = 700000;

    private readonly string _baseDesechable = $"ADRTrack_Verif_TomaQr_{Guid.NewGuid():N}";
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

        SqlConnection.ClearAllPools();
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
    /// El choque forzado: Luis lee el lote sin tomar y, justo antes de guardar su toma, se detiene
    /// hasta que Carmen termina la suya. Su guardado choca con la RowVersion, se relee el lote y
    /// recibe el 409 con el nombre de Carmen. Sin la pausa sería una carrera: con READ COMMITTED el
    /// segundo suele leer la toma ya hecha y nunca pasa por el choque.
    /// </summary>
    [SkippableFact]
    public async Task Toma_DosAlMismoTiempo_UnoGanaElOtroConflict()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        var lote = await LoteEntregadoAsync();

        var pausa = new PausaAntesDeGuardar();
        await using var deCarmen = Contexto();
        await using var deLuis = Contexto(pausa);
        // Se arman antes (siembran los perfiles una sola vez); solo la toma corre a la vez.
        var carmen = TomaQrSedeTests.Carmen(deCarmen);
        var luis = TomaQrSedeTests.Luis(deLuis);

        var deLuisTarea = Task.Run(() => luis.ObtenerLotePorTokenAsync(lote.Token, Celular));
        // Luis ya leyó el lote sin tomar y está por guardar su toma.
        await pausa.Detenido.Task.WaitAsync(Espera);
        Result<LoteSedeResponse> ganador;
        try
        {
            ganador = await carmen.ObtenerLotePorTokenAsync(lote.Token, Celular);
        }
        finally
        {
            pausa.Seguir.TrySetResult();
        }
        var perdedor = await deLuisTarea.WaitAsync(Espera);

        Assert.True(ganador.IsSuccess, ganador.Error);
        Assert.Equal("Carmen Rosario", ganador.Value!.EscaneadoPor);
        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (perdedor.ErrorType, perdedor.Error));
        // Pasó de verdad por el choque de concurrencia (y no por leer la toma ya hecha).
        Assert.Equal(1, pausa.Choques);
        await QuedoTomadoPorAsync(lote, "Carmen Rosario");
    }

    /// <summary>Sin pausa: la carrera libre. Gane quien gane, exactamente uno toma y el otro recibe 409.</summary>
    [SkippableFact]
    public async Task Toma_CarreraLibre_UnoGanaElOtroConflict()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        var lote = await LoteEntregadoAsync();

        await using var deCarmen = Contexto();
        await using var deLuis = Contexto();
        var carmen = TomaQrSedeTests.Carmen(deCarmen);
        var luis = TomaQrSedeTests.Luis(deLuis);
        var resultados = await Task.WhenAll(
            Task.Run(() => carmen.ObtenerLotePorTokenAsync(lote.Token, Celular)),
            Task.Run(() => luis.ObtenerLotePorTokenAsync(lote.Token, Celular)));

        var ganador = Assert.Single(resultados, x => x.IsSuccess);
        var perdedor = Assert.Single(resultados, x => x.IsFailure);
        Assert.Equal(ErrorType.Conflict, perdedor.ErrorType);
        Assert.Equal($"Ya lo está recibiendo {ganador.Value!.EscaneadoPor}.", perdedor.Error);
        await QuedoTomadoPorAsync(lote, ganador.Value.EscaneadoPor!);
    }

    /// <summary>
    /// Lo mismo en Tecnología: Marta lee el lote de Trámite sin tomar y se detiene justo antes de
    /// guardar su toma; Pedro lo toma entero. El guardado de Marta choca con la RowVersion de
    /// TrasladosTramite (agregada para esto), se relee el lote y recibe el 409 con el nombre de Pedro.
    /// </summary>
    [SkippableFact]
    public async Task TomaTecnologia_DosAlMismoTiempo_UnoGanaElOtroConflict()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        EntregaTramiteResponse lote;
        await using (var db = Contexto())
        {
            var e = await EscenarioCustodia.CrearAsync(db);
            var envios = new[] { await EnTransportacionAsync(e, 2), await EnTransportacionAsync(e, 1) };
            await RecepcionTramiteConsultaTests.RecogerAsync(db, RecepcionTramiteConsultaTests.Tramite(db), envios);
            lote = await RecepcionTramiteConsultaTests.EntregarAsync(db, RecepcionTramiteConsultaTests.Tramite(db), envios);
        }

        var pausa = new PausaAntesDeGuardar();
        await using var dePedro = Contexto();
        await using var deMarta = Contexto(pausa);
        // Se arman antes (los perfiles ya están sembrados); solo la toma corre a la vez.
        var pedro = TomaQrTecnologiaTests.PedroTec(dePedro);
        var marta = TomaQrTecnologiaTests.MartaTec(deMarta);

        var deMartaTarea = Task.Run(() => marta.ObtenerLotePorTokenAsync(lote.Token, Celular));
        // Marta ya leyó el lote sin tomar y está por guardar su toma.
        await pausa.Detenido.Task.WaitAsync(Espera);
        Result<LoteTramiteRecepcionResponse> ganador;
        try
        {
            ganador = await pedro.ObtenerLotePorTokenAsync(lote.Token, Celular);
        }
        finally
        {
            pausa.Seguir.TrySetResult();
        }
        var perdedor = await deMartaTarea.WaitAsync(Espera);

        Assert.True(ganador.IsSuccess, ganador.Error);
        Assert.Equal(TomaQrTecnologiaTests.Pedro, ganador.Value!.EscaneadoPor);
        Assert.Equal((ErrorType.Conflict, $"Ya lo está recibiendo {TomaQrTecnologiaTests.Pedro}."), (perdedor.ErrorType, perdedor.Error));
        // Pasó de verdad por el choque de concurrencia (y no por leer la toma ya hecha).
        Assert.Equal(1, pausa.Choques);

        await using var c = Contexto();
        var filas = await c.TrasladosTramite.AsNoTracking().Where(x => x.TokenEntrega == lote.Token).ToListAsync();
        Assert.Equal(2, filas.Count);
        Assert.All(filas, x =>
        {
            Assert.Equal(RecepcionTramiteConsultaTests.UsuarioSoporte, x.EscaneoEntregaPorUsuarioId);
            Assert.Equal(TomaQrTecnologiaTests.Pedro, x.NombreEscaneoEntrega);
        });
        var escaneos = await c.EventosCustodia.AsNoTracking().Where(x => x.Tipo == TiposEventoCustodia.EscaneoTecnologia).ToListAsync();
        Assert.Equal(filas.Select(x => x.EnvioId).Order(), escaneos.Select(x => x.EnvioId).Order());
        Assert.All(escaneos, x => Assert.Equal(RecepcionTramiteConsultaTests.UsuarioSoporte, x.UsuarioId));
    }

    /// <summary>
    /// Lo que de verdad quedó en la base: las dos filas del lote con el ganador y exactamente un
    /// ESCANEO_SEDE por envío (dos), todos suyos.
    /// </summary>
    private async Task QuedoTomadoPorAsync(EntregaSedeResponse lote, string nombre)
    {
        await using var c = Contexto();
        var filas = await c.AsignacionesChofer.AsNoTracking().Where(x => x.TokenEntregaSede == lote.Token).ToListAsync();
        Assert.Equal(2, filas.Count);
        Assert.All(filas, x => Assert.Equal(nombre, x.NombreEscaneoSede));
        Assert.Single(filas.Select(x => x.EscaneoSedePorUsuarioId).Distinct());
        var escaneos = await c.EventosCustodia.AsNoTracking().Where(x => x.Tipo == TiposEventoCustodia.EscaneoSede).ToListAsync();
        Assert.Equal(2, escaneos.Count);
        Assert.Equal(filas.Select(x => x.EnvioId).Order(), escaneos.Select(x => x.EnvioId).Order());
        Assert.All(escaneos, x => Assert.Equal(filas[0].EscaneoSedePorUsuarioId, x.UsuarioId));
    }

    /// <summary>Dos envíos en camino con Ramón, entregados juntos en la sede (un lote).</summary>
    private async Task<EntregaSedeResponse> LoteEntregadoAsync()
    {
        await using var db = Contexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await EnCaminoAsync(e, 2), await EnCaminoAsync(e, 1) };
        return await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envios);
    }

    /// <summary>
    /// Como <see cref="RecepcionSedeConfirmarTests.EnCaminoAsync"/>, pero con ticket y etiqueta
    /// únicos por equipo: EscenarioCustodia usa el ticket "1001" fijo, que en SQL Server choca con
    /// UX_EnvioEquipos_TicketApertura (InMemory no aplica índices únicos).
    /// </summary>
    private static async Task<Envio> EnCaminoAsync(EscenarioCustodia e, int equipos)
    {
        var envio = await ConEquiposUnicosAsync(e, EstadoEnvioCodigos.EnTransito, equipos);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, e.Chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        a.FechaConfirmacion = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    /// <summary>Un envío en Transportación (hacia Tecnología) para que Trámite lo recoja, con equipos únicos.</summary>
    private static Task<Envio> EnTransportacionAsync(EscenarioCustodia e, int equipos) =>
        ConEquiposUnicosAsync(e, EstadoEnvioCodigos.RecibidoPorTransportacion, equipos);

    private static async Task<Envio> ConEquiposUnicosAsync(EscenarioCustodia e, string estado, int equipos)
    {
        var envio = await e.EnvioAsync(estado, equipos: 0);
        var tipo = await e.Db.TiposEquipo.FirstAsync();
        for (var i = 0; i < equipos; i++)
        {
            var equipo = new Equipo
            {
                CodigoActivo = $"ADR-{Guid.NewGuid():N}"[..12],
                NumeroSerie = $"SN-{Guid.NewGuid():N}"[..12],
                TipoEquipoId = tipo.TipoEquipoId,
                UbicacionActualId = envio.UbicacionOrigenId,
                Marca = "Dell",
                Modelo = "Latitude"
            };
            e.Db.Equipos.Add(equipo);
            await e.Db.SaveChangesAsync();
            e.Db.EnvioEquipos.Add(new EnvioEquipo
            {
                EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = $"{Interlocked.Increment(ref _ticket)}",
                Observaciones = "x", UsuarioSolicitanteId = EscenarioCustodia.UsuarioFilial
            });
            await e.Db.SaveChangesAsync();
        }
        return envio;
    }

    private SistemaEnviosDbContext Contexto(IInterceptor? interceptor = null)
    {
        // Con reintentos, como en producción (DependencyInjection).
        var opciones = new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer(_cadena, sql => sql.EnableRetryOnFailure(3))
            // Como en la API: cada movimiento del historial guarda el nombre de su estado.
            .AddInterceptors(new SelloNombreEstadoInterceptor());
        if (interceptor is not null) opciones.AddInterceptors(interceptor);
        return new(opciones.Options);
    }

    /// <summary>
    /// En el primer guardado avisa que está por guardar y espera la orden de seguir; cuenta los
    /// choques de concurrencia que vea fallar.
    /// </summary>
    private sealed class PausaAntesDeGuardar : SaveChangesInterceptor
    {
        private int _guardados;
        private int _choques;

        public TaskCompletionSource Detenido { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Seguir { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Choques => _choques;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _guardados) == 1)
            {
                Detenido.TrySetResult();
                await Seguir.Task.WaitAsync(Espera, cancellationToken);
            }
            return result;
        }

        /// <summary>EF avisa aquí justo antes de lanzar DbUpdateConcurrencyException (la RowVersion no coincidió).</summary>
        public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
            ConcurrencyExceptionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _choques);
            return ValueTask.FromResult(result);
        }
    }
}
