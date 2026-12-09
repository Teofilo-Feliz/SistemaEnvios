using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Services.Custodia;
using static SistemaEnvios.Tests.Services.Custodia.RecepcionTramiteConsultaTests;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// La confirmación de lo que entrega Trámite es todo o nada sobre el lote, con dos guardados por
/// envío dentro de una sola transacción. Eso solo lo demuestra el motor real: InMemory ignora las
/// transacciones, y tampoco aplica las CHECK ni bloquea filas entre dos confirmaciones a la vez.
///
/// Escribe, así que monta su propia base desechable (como <see cref="AsignacionEquiposSqlServerTests"/>)
/// en vez de tocar aquella a la que apunte SISTEMAENVIOS_TEST_SQL.
/// </summary>
public sealed class RecepcionTramiteSqlServerTests : IAsyncLifetime
{
    private static readonly DatosDispositivo Pc = new("10.0.0.8", "Firefox", null, null);
    private static string? CadenaBase => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    private readonly string _baseDesechable = $"ADRTrack_Verif_RecTramite_{Guid.NewGuid():N}";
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
    /// A y B van en el mismo lote (mismo QR). A, con un equipo dañado, se recibe entero —sus dos
    /// guardados, incluida la limpieza de su QR— y después falla el cierre de B, todo recibido, por
    /// no estar configurado el paso ENTREGADO_TECNOLOGIA -> RECIBIDO_TECNOLOGIA (el de A, con
    /// incidencia, sí lo está). Nada de A puede quedar: ni su recepción ni su QR borrado.
    /// </summary>
    [SkippableFact]
    public async Task Recibir_FallaElCierreDelSegundo_NoQuedaNadaDelPrimero()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        Envio a, b;
        EntregaTramiteResponse lote;
        List<int> equiposA;
        int filialId;
        await using (var db = Contexto())
        {
            var e = await EscenarioCustodia.CrearAsync(db);
            filialId = e.Filial.UbicacionId;
            a = await EnvioAsync(e, 2);
            b = await EnvioAsync(e, 1);
            await RecogerAsync(db, Tramite(db), a, b);
            lote = await EntregarAsync(db, Tramite(db), a, b);
            // Sin el paso ENTREGADO_TECNOLOGIA -> RECIBIDO_TECNOLOGIA el cierre de B (sin incidencia)
            // falla; el de A (con incidencia) va a RECIBIDO_TECNOLOGIA_INCIDENCIA y sí pasa.
            var entregado = e.Estados[EstadoEnvioCodigos.EntregadoATecnologia].EstadoEnvioId;
            var recibido = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
            foreach (var t in await db.TransicionesEstadoEnvio.Where(x => x.EstadoOrigenId == entregado && x.EstadoDestinoId == recibido).ToListAsync())
                t.Activo = false;
            await db.SaveChangesAsync();
            equiposA = await EquiposAsync(db, a);
        }

        Result<RecibirDeTramiteResponse> r;
        await using (var db = Contexto())
        {
            var equiposB = await EquiposAsync(db, b);
            r = await RecepcionTramiteConfirmarTests.Servicio(db).RecibirAsync(new RecibirDeTramiteRequest
            {
                Via = ViaRecepcionTramiteEnum.Qr,
                Token = lote.Token,
                Envios =
                [
                    new RecogerEnvioRequest
                    {
                        EnvioId = a.EnvioId,
                        Equipos =
                        [
                            new EquipoRecogidoRequest { EnvioEquipoId = equiposA[0], Resultado = ResultadoRecogidaEquipoEnum.Danado, Comentario = "Pantalla rota." },
                            new EquipoRecogidoRequest { EnvioEquipoId = equiposA[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                        ]
                    },
                    new RecogerEnvioRequest
                    {
                        EnvioId = b.EnvioId,
                        Equipos = [.. equiposB.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                    }
                ]
            }, Pc);
        }

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.StartsWith($"El envío {b.NumeroEnvio}: ", r.Error);

        // Comprobación con un contexto nuevo: lo que de verdad quedó en la base.
        await using var c = Contexto();
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia,
            await c.Envios.Where(x => x.EnvioId == a.EnvioId).Select(x => x.EstadoEnvio.Codigo).SingleAsync());
        Assert.Equal(EstadoEnvioCodigos.EntregadoATecnologia,
            await c.Envios.Where(x => x.EnvioId == b.EnvioId).Select(x => x.EstadoEnvio.Codigo).SingleAsync());
        Assert.Equal(0, await c.Recepciones.CountAsync());
        Assert.Equal(0, await c.RecepcionEquipos.CountAsync());
        Assert.Equal(0, await c.Incidencias.CountAsync());
        Assert.Equal(0, await c.Notificaciones.CountAsync(x => x.Tipo == AvisosDeCustodia.TipoProblemaEnTecnologia));
        Assert.Equal(0, await c.EventosCustodia.CountAsync(x => x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite));
        Assert.Equal(0, await c.HistorialEstadosEnvio.CountAsync(x => x.EnvioId == a.EnvioId
            && x.Observaciones != null && x.Observaciones.StartsWith("Recibido en Tecnología")));
        var trasladoA = await c.TrasladosTramite.AsNoTracking().SingleAsync(x => x.EnvioId == a.EnvioId);
        Assert.True(trasladoA.Activo);
        Assert.Equal(lote.Token, trasladoA.TokenEntrega);
        Assert.Equal(lote.Codigo, trasladoA.CodigoEntrega);
        Assert.NotNull(trasladoA.FechaCodigoEntrega);
        Assert.NotNull(trasladoA.VenceCodigoEntrega);
        var trasladoB = await c.TrasladosTramite.AsNoTracking().SingleAsync(x => x.EnvioId == b.EnvioId);
        Assert.True(trasladoB.Activo);
        Assert.Equal(lote.Token, trasladoB.TokenEntrega);
        Assert.Null(trasladoB.EntregadoPorUsuarioId);
        Assert.All(await c.EnvioEquipos.Where(x => x.EnvioId == a.EnvioId).Select(x => x.Equipo.UbicacionActualId).ToListAsync(),
            x => Assert.Equal(filialId, x));
    }

    /// <summary>
    /// Un equipo en Falta entra con incidencia y su comentario (CK_RecepcionEquipos_Incidencia) y
    /// no se mueve a Tecnología; el recibido sí.
    /// </summary>
    [SkippableFact]
    public async Task Recibir_EquipoEnFalta_CumpleLaCheckYNoSeMueve()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        Envio envio;
        EntregaTramiteResponse lote;
        List<int> equipos;
        int filialId, tecnologiaId;
        await using (var db = Contexto())
        {
            var e = await EscenarioCustodia.CrearAsync(db);
            (filialId, tecnologiaId) = (e.Filial.UbicacionId, e.Tecnologia.UbicacionId);
            envio = await EnvioAsync(e, 2);
            await RecogerAsync(db, Tramite(db), envio);
            lote = await EntregarAsync(db, Tramite(db), envio);
            equipos = await EquiposAsync(db, envio);
        }
        // La CHECK existe en la base: sin ella la prueba no demostraría nada.
        await using (var conexion = new SqlConnection(_cadena))
        {
            await conexion.OpenAsync();
            await using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_RecepcionEquipos_Incidencia'", conexion);
            Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
        }

        Result<RecibirDeTramiteResponse> r;
        await using (var db = Contexto())
        {
            r = await RecepcionTramiteConfirmarTests.Servicio(db).RecibirAsync(new RecibirDeTramiteRequest
            {
                Via = ViaRecepcionTramiteEnum.Qr,
                Token = lote.Token,
                Envios =
                [
                    new RecogerEnvioRequest
                    {
                        EnvioId = envio.EnvioId,
                        Equipos =
                        [
                            new EquipoRecogidoRequest { EnvioEquipoId = equipos[0], Resultado = ResultadoRecogidaEquipoEnum.Falta, Comentario = "No venía en la caja." },
                            new EquipoRecogidoRequest { EnvioEquipoId = equipos[1], Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                        ]
                    }
                ]
            }, Pc);
        }

        Assert.True(r.IsSuccess, r.Error);
        await using var c = Contexto();
        Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia,
            await c.Envios.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EstadoEnvio.Codigo).SingleAsync());
        var filas = await c.RecepcionEquipos.AsNoTracking().OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal([EstadoRecepcionEquipoEnum.VerificadoConIncidencia, EstadoRecepcionEquipoEnum.Verificado],
            filas.Select(x => x.EstadoRecepcionEquipo));
        Assert.Equal("No venía en la caja.", filas[0].Observaciones);
        var ubicaciones = await c.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId)
            .Select(x => x.Equipo.UbicacionActualId).ToListAsync();
        Assert.Equal([filialId, tecnologiaId], ubicaciones);
        Assert.Equal(TiposIncidencia.Faltante, (await c.Incidencias.SingleAsync()).Tipo);
    }

    /// <summary>
    /// Dos de soporte confirman el mismo QR a la vez, cada uno con su contexto: uno gana y el otro
    /// recibe quién se le adelantó; nada se duplica. Varias rondas, para cruzar las dos carreras
    /// posibles (el segundo llega tarde a la revisión, o choca al guardar).
    /// </summary>
    [SkippableFact]
    public async Task Recibir_DosALaVez_UnoGanaYElOtroConflict()
    {
        Skip.If(string.IsNullOrWhiteSpace(CadenaBase), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using (var db = Contexto()) await EscenarioCustodia.CrearAsync(db);

        for (var ronda = 0; ronda < 20; ronda++)
        {
            Envio envio;
            EntregaTramiteResponse lote;
            List<int> equipos;
            await using (var db = Contexto())
            {
                var e = await EscenarioAsync(db);
                envio = await EnvioAsync(e, 2);
                await RecogerAsync(db, Tramite(db), envio);
                lote = await EntregarAsync(db, Tramite(db), envio);
                equipos = await EquiposAsync(db, envio);
            }
            RecibirDeTramiteRequest Pedido() => new()
            {
                Via = ViaRecepcionTramiteEnum.Qr,
                Token = lote.Token,
                Envios =
                [
                    new RecogerEnvioRequest
                    {
                        EnvioId = envio.EnvioId,
                        Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
                    }
                ]
            };

            // Los servicios se arman antes (siembran perfiles); solo la confirmación corre a la vez.
            await using var db1 = Contexto();
            await using var db2 = Contexto();
            IUserContext pedro = new FakeUserContextConNombre(UsuarioSoporte, "Pedro Soporte", [RolTecnologia]);
            IUserContext rosa = new FakeUserContextConNombre(Guid.NewGuid(), "Rosa Soporte", [RolTecnologia]);
            var s1 = RecepcionTramiteConfirmarTests.Servicio(db1, usuario: pedro);
            var s2 = RecepcionTramiteConfirmarTests.Servicio(db2, usuario: rosa);
            var resultados = await Task.WhenAll(
                Task.Run(() => s1.RecibirAsync(Pedido(), Pc)),
                Task.Run(() => s2.RecibirAsync(Pedido(), Pc)));

            Assert.Equal(1, resultados.Count(x => x.IsSuccess));
            var ganador = resultados[0].IsSuccess ? "Pedro Soporte" : "Rosa Soporte";
            var perdedor = resultados.Single(x => x.IsFailure);
            Assert.Equal(ErrorType.Conflict, perdedor.ErrorType);
            Assert.Equal($"El envío {envio.NumeroEnvio} ya lo confirmó {ganador}.", perdedor.Error);

            await using var c = Contexto();
            Assert.Equal(1, await c.Recepciones.CountAsync(x => x.EnvioId == envio.EnvioId));
            Assert.Equal(2, await c.RecepcionEquipos.CountAsync(x => x.Recepcion.EnvioId == envio.EnvioId));
            Assert.Equal(1, await c.EventosCustodia.CountAsync(x => x.EnvioId == envio.EnvioId
                && x.Tipo == TiposEventoCustodia.RecepcionTecnologiaTramite));
            Assert.Equal(EstadoEnvioCodigos.RecibidoPorTecnologia,
                await c.Envios.Where(x => x.EnvioId == envio.EnvioId).Select(x => x.EstadoEnvio.Codigo).SingleAsync());
        }
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>El escenario ya sembrado en la base, para seguir creando envíos sobre él.</summary>
    private static async Task<EscenarioCustodia> EscenarioAsync(SistemaEnviosDbContext db) => new()
    {
        Db = db,
        Estados = await db.EstadosEnvio.ToDictionaryAsync(x => x.Codigo),
        Filial = await db.Ubicaciones.SingleAsync(x => x.Tipo == TipoUbicacionEnum.Filial),
        Tecnologia = await db.Ubicaciones.SingleAsync(x => x.Tipo == TipoUbicacionEnum.Tecnologia),
        Chofer = await db.ChoferesInternos.SingleAsync(x => x.UsuarioId == EscenarioCustodia.UsuarioChofer),
        OtroChofer = await db.ChoferesInternos.SingleAsync(x => x.UsuarioId == EscenarioCustodia.UsuarioOtroChofer),
        TipoInterno = await db.TiposTransporte.SingleAsync(x => x.Codigo == "INTERNO"),
        TipoPrivado = await db.TiposTransporte.SingleAsync(x => x.Codigo == "PRIVADO")
    };

    /// <summary>
    /// Como <see cref="EscenarioCustodia.EnvioEnTransportacionAsync"/>, pero cada equipo con su
    /// propio ticket: en SQL Server UX_EnvioEquipos_TicketApertura no admite repetirlo.
    /// </summary>
    private static async Task<Envio> EnvioAsync(EscenarioCustodia e, int equipos)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, equipos: 0);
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

    private static int _ticket = 500000;

    private static Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, Envio envio) =>
        db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();

    private SistemaEnviosDbContext Contexto() =>
        // Con reintentos, como en producción (DependencyInjection): con ellos una transacción abierta
        // a mano sin la estrategia de ejecución no se admite.
        new(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseSqlServer(_cadena, sql => sql.EnableRetryOnFailure(3)).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);
}
