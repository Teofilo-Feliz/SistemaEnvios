using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// Lo que 20261105_CustodiaChofer.sql tiene que dejar en la base. Como la máquina de estados, vive
/// en datos y ninguna prueba unitaria lo protege: al recrear la base desde el script maestro se
/// puede perder sin que nada deje de compilar.
/// </summary>
public sealed class CustodiaEsquemaSqlServerTests
{
    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    [SkippableFact]
    public async Task ParametrosIniciales_ConSuRango()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var rangos = await db.ParametrosSistema.AsNoTracking()
            .ToDictionaryAsync(x => x.Codigo, x => (x.Minimo, x.Maximo));

        // Se comprueban los rangos y no los valores: el superadministrador puede haberlos ajustado.
        Assert.Equal((5, 120), rangos[ParametrosSistemaCodigos.MinAlertaEscaneo]);
        // Sección Códigos QR (20261202_CodigosQrConfigurables.sql): de 5 min a 7 días, cada uno.
        foreach (var codigo in ParametrosSistemaCodigos.DeCodigosQr)
            Assert.Equal((5, 10080), rangos[codigo]);
        Assert.Equal((1, 72), rangos[ParametrosSistemaCodigos.HorasAlertaRecepcionFilial]);
        Assert.Equal((1, 30), rangos[ParametrosSistemaCodigos.MinIntervaloRevisionAlertas]);
        // Trámite y Archivo (20261127_TramiteArchivo.sql): mismo rango que la recepción en filial.
        Assert.Equal((1, 72), rangos[ParametrosSistemaCodigos.HorasAlertaRecogidaTramite]);
        Assert.Equal((1, 72), rangos[ParametrosSistemaCodigos.HorasAlertaTrasladoTramite]);
        // Más configurables (20261202_MasConfigurables.sql).
        Assert.Equal((1, 168), rangos[ParametrosSistemaCodigos.HorasAvisoProblemaTecnologia]);
        Assert.Equal((1, 30), rangos[ParametrosSistemaCodigos.DiasRevalidacionRechazoGlpi]);
        Assert.Equal((1, 30), rangos[ParametrosSistemaCodigos.MaxEnviosPorSalida]);
        Assert.Equal((1, 200), rangos[ParametrosSistemaCodigos.MaxEquiposPorAsignacion]);
        Assert.Equal((3, 100), rangos[ParametrosSistemaCodigos.MinCaracteresMotivo]);
        Assert.Equal((1, 92), rangos[ParametrosSistemaCodigos.DiasHistorialPorDefecto]);
        Assert.Equal((0, 1), rangos[ParametrosSistemaCodigos.SonidoNotificacionesActivo]);
        // Plan del día (20261208_PlanDelDia.sql): interruptor sí/no.
        Assert.Equal((0, 1), rangos[ParametrosSistemaCodigos.PlanDiarioRequerido]);
        // Calendario laboral (20261209_CalendarioLaboral.sql): máscara de 7 días e interruptor.
        Assert.Equal((1, 127), rangos[ParametrosSistemaCodigos.DiasLaborables]);
        Assert.Equal((0, 1), rangos[ParametrosSistemaCodigos.AlertasSoloTiempoLaboral]);
        // Un solo intervalo de pantallas (20261209_IntervaloPantallas.sql): de 15 s a 5 min.
        Assert.Equal((15, 300), rangos[ParametrosSistemaCodigos.SegActualizacionPantallas]);
    }

    [SkippableTheory]
    [InlineData(EstadoEnvioCodigos.EntregadoAChofer)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorChofer)]
    [InlineData(EstadoEnvioCodigos.PendienteRecepcionFilial)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorTramiteArchivo)]
    [InlineData(EstadoEnvioCodigos.EntregadoATecnologia)]
    public async Task EstadoDeCustodia_EstaActivoYNoEsFinal(string codigo)
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var estado = await db.EstadosEnvio.AsNoTracking().SingleOrDefaultAsync(x => x.Codigo == codigo);

        Assert.NotNull(estado);
        Assert.True(estado!.Activo, $"{codigo} debe estar activo.");
        Assert.False(estado.EsFinal, $"{codigo} no cierra el flujo.");
    }

    [SkippableFact]
    public async Task SoloSuperAdministradorTieneParametrosAdministrar()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var claves = await db.PermisosPorPosicion.AsNoTracking()
            .Where(x => x.Permiso == "parametros.administrar")
            .Select(x => x.Posicion)
            .ToListAsync();

        Assert.Equal(["SuperAdministrador"], claves);
    }

    /// <summary>
    /// El índice único filtrado es la última defensa contra dos tramos vivos del mismo envío. Se
    /// prueba con SQL directo dentro de una transacción que se revierte: no deja datos.
    /// </summary>
    [SkippableFact]
    public async Task SegundaAsignacionActivaDelMismoEnvio_LaRechazaLaBase()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();

        var datos = await new SqlCommand("""
            SELECT TOP (1) t.EnvioId, t.TransporteId, c.ChoferInternoId, e.EstadoEnvioId
            FROM dbo.Transportes t
            CROSS JOIN (SELECT TOP (1) ChoferInternoId FROM dbo.ChoferesInternos) c
            CROSS JOIN (SELECT TOP (1) EstadoEnvioId FROM dbo.EstadosEnvio) e
            """, conexion, transaccion).ExecuteReaderAsync();
        // El lector se cierra antes de saltar: abierto, el rollback de la transacción falla.
        var hay = await datos.ReadAsync();
        var (envio, transporte, chofer, estado) = hay ? (datos.GetInt32(0), datos.GetInt32(1), datos.GetInt32(2), datos.GetInt32(3)) : default;
        await datos.CloseAsync();
        Skip.IfNot(hay, "La base no tiene ningún transporte para probar.");

        const string insertar = """
            INSERT INTO dbo.AsignacionesChofer
                (EnvioId, TransporteId, ChoferInternoId, EstadoOrigenId, EntregadoPorUsuarioId, TokenQr, FechaEntrega, Resultado, Activa)
            VALUES (@envio, @transporte, @chofer, @estado, NEWID(), NEWID(), SYSUTCDATETIME(), 1, 1);
            """;
        SqlCommand Comando()
        {
            var cmd = new SqlCommand(insertar, conexion, transaccion);
            cmd.Parameters.AddWithValue("@envio", envio);
            cmd.Parameters.AddWithValue("@transporte", transporte);
            cmd.Parameters.AddWithValue("@chofer", chofer);
            cmd.Parameters.AddWithValue("@estado", estado);
            return cmd;
        }

        // Si el envío ya tuviera un tramo activo de verdad, la primera ya falla: también vale.
        var error = await Record.ExceptionAsync(async () =>
        {
            await Comando().ExecuteNonQueryAsync();
            await Comando().ExecuteNonQueryAsync();
        });

        await transaccion.RollbackAsync();
        var sql = Assert.IsType<SqlException>(error);
        Assert.Equal(2601, sql.Number);
    }

    /// <summary>
    /// Un solo traslado de Trámite y Archivo vivo por envío (UX_TrasladosTramite_EnvioActivo): si
    /// dos personas recogen el mismo envío a la vez, la base rechaza la segunda. Un traslado ya
    /// cerrado (Activo = 0) no estorba. SQL directo en una transacción que se revierte.
    /// </summary>
    [SkippableFact]
    public async Task TrasladoActivoUnicoPorEnvio()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();

        var leido = await new SqlCommand("SELECT TOP (1) EnvioId FROM dbo.Envios ORDER BY EnvioId", conexion, transaccion)
            .ExecuteScalarAsync();
        if (leido is null) await transaccion.RollbackAsync();
        Skip.If(leido is null, "La base no tiene ningún envío para probar.");
        var envio = Convert.ToInt32(leido);

        // Se vacían los traslados del envío para partir de cero (se revierte al final).
        await new SqlCommand($"DELETE FROM dbo.TrasladosTramite WHERE EnvioId = {envio};", conexion, transaccion)
            .ExecuteNonQueryAsync();

        SqlCommand Comando(bool activo)
        {
            var cmd = new SqlCommand("""
                INSERT INTO dbo.TrasladosTramite (EnvioId, UsuarioId, NombreUsuario, FechaRecogida, Activo)
                VALUES (@envio, NEWID(), N'Trámite de prueba', SYSUTCDATETIME(), @activo);
                """, conexion, transaccion);
            cmd.Parameters.AddWithValue("@envio", envio);
            cmd.Parameters.AddWithValue("@activo", activo);
            return cmd;
        }

        await Comando(activo: false).ExecuteNonQueryAsync();
        await Comando(activo: true).ExecuteNonQueryAsync();
        var error = await Record.ExceptionAsync(() => Comando(activo: true).ExecuteNonQueryAsync());

        await transaccion.RollbackAsync();
        var sql = Assert.IsType<SqlException>(error);
        Assert.Equal(2601, sql.Number);
    }

    /// <summary>
    /// Un vehículo con un solo chofer no terminado por día (UX_PlanesDiaChofer_VehiculoActivo): si
    /// dos pantallas se lo dan a la vez a dos choferes, la base rechaza la segunda. Si el primero ya
    /// terminó su ruta (TerminoRuta = 1), el vehículo queda libre. SQL directo en una transacción
    /// que se revierte.
    /// </summary>
    [SkippableFact]
    public async Task VehiculoConDosChoferesNoTerminados_LaRechazaLaBase()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();

        // Dos choferes y un vehículo; si faltan, se crean (se revierte al final).
        await new SqlCommand("""
            IF (SELECT COUNT(*) FROM dbo.ChoferesInternos) < 2
                INSERT INTO dbo.ChoferesInternos (NombreCompleto, NumeroEmpleado, Activo)
                VALUES (N'Chofer de prueba 1', N'PRUEBA-PLAN-1', 1), (N'Chofer de prueba 2', N'PRUEBA-PLAN-2', 1);
            IF NOT EXISTS (SELECT 1 FROM dbo.Vehiculos)
                INSERT INTO dbo.Vehiculos (Placa, Marca, Modelo, Color, Tipo) VALUES (N'PRUEBAPLAN', N'Toyota', N'Hilux', N'Blanco', 2);
            """, conexion, transaccion).ExecuteNonQueryAsync();

        var datos = await new SqlCommand("""
            SELECT TOP (2) c.ChoferInternoId, v.VehiculoId
            FROM dbo.ChoferesInternos c
            CROSS JOIN (SELECT TOP (1) VehiculoId FROM dbo.Vehiculos ORDER BY VehiculoId) v
            ORDER BY c.ChoferInternoId
            """, conexion, transaccion).ExecuteReaderAsync();
        var choferes = new List<int>();
        var vehiculo = 0;
        while (await datos.ReadAsync())
        {
            choferes.Add(datos.GetInt32(0));
            vehiculo = datos.GetInt32(1);
        }
        await datos.CloseAsync();

        // Una fecha lejana para no chocar con planes reales.
        var fecha = new DateTime(2099, 1, 1);
        await new SqlCommand("DELETE FROM dbo.PlanesDiaChofer WHERE Fecha = @fecha;", conexion, transaccion)
        {
            Parameters = { new SqlParameter("@fecha", System.Data.SqlDbType.Date) { Value = fecha } }
        }.ExecuteNonQueryAsync();

        SqlCommand Insertar(int chofer, bool termino)
        {
            var cmd = new SqlCommand("""
                INSERT INTO dbo.PlanesDiaChofer (Fecha, ChoferInternoId, VehiculoId, TerminoRuta, EsEmergencia)
                VALUES (@fecha, @chofer, @vehiculo, @termino, 0);
                """, conexion, transaccion);
            cmd.Parameters.Add(new SqlParameter("@fecha", System.Data.SqlDbType.Date) { Value = fecha });
            cmd.Parameters.AddWithValue("@chofer", chofer);
            cmd.Parameters.AddWithValue("@vehiculo", vehiculo);
            cmd.Parameters.AddWithValue("@termino", termino);
            return cmd;
        }

        // Dos no terminados con el mismo vehículo: la segunda falla.
        await Insertar(choferes[0], termino: false).ExecuteNonQueryAsync();
        var error = await Record.ExceptionAsync(() => Insertar(choferes[1], termino: false).ExecuteNonQueryAsync());

        // El primero terminó su ruta: el segundo entra.
        await new SqlCommand("UPDATE dbo.PlanesDiaChofer SET TerminoRuta = 1, FechaTerminoRuta = SYSUTCDATETIME() WHERE Fecha = @fecha;", conexion, transaccion)
        {
            Parameters = { new SqlParameter("@fecha", System.Data.SqlDbType.Date) { Value = fecha } }
        }.ExecuteNonQueryAsync();
        var trasTerminar = await Record.ExceptionAsync(() => Insertar(choferes[1], termino: false).ExecuteNonQueryAsync());

        await transaccion.RollbackAsync();
        var sql = Assert.IsType<SqlException>(error);
        Assert.Equal(2601, sql.Number);
        Assert.Null(trasTerminar);
    }

    private static SistemaEnviosDbContext Contexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>().UseSqlServer(Cadena).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);
}
