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
        Assert.Equal((1, 168), rangos[ParametrosSistemaCodigos.HorasVencimientoQr]);
        Assert.Equal((1, 72), rangos[ParametrosSistemaCodigos.HorasAlertaRecepcionFilial]);
        Assert.Equal((1, 30), rangos[ParametrosSistemaCodigos.MinIntervaloRevisionAlertas]);
    }

    [SkippableTheory]
    [InlineData(EstadoEnvioCodigos.EntregadoAChofer)]
    [InlineData(EstadoEnvioCodigos.RecibidoPorChofer)]
    [InlineData(EstadoEnvioCodigos.PendienteRecepcionFilial)]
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

    private static SistemaEnviosDbContext Contexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>().UseSqlServer(Cadena).Options);
}
