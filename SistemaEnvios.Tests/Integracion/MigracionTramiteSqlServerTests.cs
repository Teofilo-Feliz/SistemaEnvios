using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SistemaEnvios.Domain.Constants;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El script de Trámite y Archivo (estados, transiciones, TrasladosTramite y parámetros). Corre
/// contra SQL Server dentro de una transacción que se revierte: deja la base como estaba antes de
/// migrar, ejecuta el script tal cual está en Database/Migrations, comprueba y no deja nada.
/// </summary>
public sealed partial class MigracionTramiteSqlServerTests
{
    private const string Script = "20261127_TramiteArchivo.sql";

    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    /// <summary>Las seis transiciones nuevas del flujo de Trámite y Archivo.</summary>
    private static readonly (string Origen, string Destino)[] Nuevas =
    [
        (EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia),
        (EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologia),
        (EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologia),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia),
    ];

    [SkippableFact]
    public async Task Script_CreaEstadosYTransiciones()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();

        Assert.Equal(("Recibido por Trámite y Archivo", false, true), await s.EstadoAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo));
        Assert.Equal(("Entregado a Tecnología", false, true), await s.EstadoAsync(EstadoEnvioCodigos.EntregadoATecnologia));
        foreach (var (origen, destino) in Nuevas)
            Assert.True(await s.TransicionActivaAsync(origen, destino), $"Falta la transición {origen} → {destino}.");

        Assert.Equal(1, await s.ContarAsync("SELECT COUNT(*) FROM sys.tables WHERE name = N'TrasladosTramite'"));
        Assert.Equal(1, await s.ContarAsync("""
            SELECT COUNT(*) FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.TrasladosTramite') AND name = N'UX_TrasladosTramite_EnvioActivo'
              AND is_unique = 1 AND has_filter = 1
            """));
        Assert.Equal(1, await s.ContarAsync("""
            SELECT COUNT(*) FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.TrasladosTramite') AND name = N'IX_TrasladosTramite_Usuario_Activo'
            """));

        Assert.Equal((4, "horas", 1, 72), await s.ParametroAsync(ParametrosSistemaCodigos.HorasAlertaRecogidaTramite));
        Assert.Equal((2, "horas", 1, 72), await s.ParametroAsync(ParametrosSistemaCodigos.HorasAlertaTrasladoTramite));
    }

    [SkippableFact]
    public async Task Script_DosVeces_NoDuplica()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();
        var estados = await s.ContarAsync("SELECT COUNT(*) FROM dbo.EstadosEnvio");
        var transiciones = await s.ContarAsync("SELECT COUNT(*) FROM dbo.TransicionesEstadoEnvio");
        var parametros = await s.ContarAsync("SELECT COUNT(*) FROM dbo.ParametrosSistema");
        var indices = await s.ContarAsync("SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TrasladosTramite')");
        await s.EjecutarScriptAsync();

        Assert.Equal(estados, await s.ContarAsync("SELECT COUNT(*) FROM dbo.EstadosEnvio"));
        Assert.Equal(transiciones, await s.ContarAsync("SELECT COUNT(*) FROM dbo.TransicionesEstadoEnvio"));
        Assert.Equal(parametros, await s.ContarAsync("SELECT COUNT(*) FROM dbo.ParametrosSistema"));
        Assert.Equal(indices, await s.ContarAsync("SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TrasladosTramite')"));
    }

    // Un parámetro ya ajustado por el superadministrador no se pisa al volver a ejecutar.
    [SkippableFact]
    public async Task Script_NoPisaUnParametroAjustado()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();
        await s.ContarAsync("UPDATE dbo.ParametrosSistema SET Valor = 9 WHERE Codigo = N'HORAS_ALERTA_RECOGIDA_TRAMITE'; SELECT 0;");
        await s.EjecutarScriptAsync();

        Assert.Equal((9, "horas", 1, 72), await s.ParametroAsync(ParametrosSistemaCodigos.HorasAlertaRecogidaTramite));
    }

    // RECIBIDO_TRANSPORTACION -> RECIBIDO_TECNOLOGIA(_INCIDENCIA) es el respaldo cuando Trámite no
    // puede ir: el script no la retira, y en una base que la tuviera apagada la vuelve a activar.
    [SkippableFact]
    public async Task Script_ConservaRespaldoDesdeTransportacion()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        await s.ContarAsync("""
            UPDATE t SET Activo = 0
            FROM dbo.TransicionesEstadoEnvio t
            JOIN dbo.EstadosEnvio o ON o.EstadoEnvioId = t.EstadoOrigenId
            JOIN dbo.EstadosEnvio d ON d.EstadoEnvioId = t.EstadoDestinoId
            WHERE o.Codigo = N'RECIBIDO_TRANSPORTACION' AND d.Codigo = N'RECIBIDO_TECNOLOGIA_INCIDENCIA';
            SELECT 0;
            """);

        await s.EjecutarScriptAsync();

        Assert.True(await s.TransicionActivaAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologia));
        Assert.True(await s.TransicionActivaAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia));
    }

    // --- Sesión: una conexión y una transacción que se revierte al final ---

    private static async Task<Sesion> SesionAsync()
    {
        var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();
        var sesion = new Sesion(conexion, transaccion);
        // Como está producción antes de migrar: sin la tabla, sin los parámetros, sin las
        // transiciones y sin los estados. Una base recreada desde SistemaEnviosDB.sql ya los trae.
        // Un estado que algún envío o historial ya usa no se puede borrar: se apaga, y el script
        // tiene que reactivarlo.
        await sesion.ContarAsync("""
            IF OBJECT_ID(N'dbo.TrasladosTramite') IS NOT NULL DROP TABLE dbo.TrasladosTramite;
            DELETE FROM dbo.ParametrosSistema
            WHERE Codigo IN (N'HORAS_ALERTA_RECOGIDA_TRAMITE', N'HORAS_ALERTA_TRASLADO_TRAMITE');

            DECLARE @Nuevos TABLE (EstadoEnvioId INT NOT NULL);
            INSERT INTO @Nuevos SELECT EstadoEnvioId FROM dbo.EstadosEnvio
            WHERE Codigo IN (N'RECIBIDO_TRAMITE_ARCHIVO', N'ENTREGADO_TECNOLOGIA');

            DELETE FROM dbo.TransicionesEstadoEnvio
            WHERE EstadoOrigenId IN (SELECT EstadoEnvioId FROM @Nuevos)
               OR EstadoDestinoId IN (SELECT EstadoEnvioId FROM @Nuevos);
            UPDATE dbo.EstadosEnvio SET Activo = 0 WHERE EstadoEnvioId IN (SELECT EstadoEnvioId FROM @Nuevos);
            DELETE FROM dbo.EstadosEnvio
            WHERE EstadoEnvioId IN (SELECT EstadoEnvioId FROM @Nuevos)
              AND NOT EXISTS (SELECT 1 FROM dbo.Envios x WHERE x.EstadoEnvioId = dbo.EstadosEnvio.EstadoEnvioId)
              AND NOT EXISTS (SELECT 1 FROM dbo.HistorialesEstadoEnvio x WHERE x.EstadoEnvioId = dbo.EstadosEnvio.EstadoEnvioId)
              AND NOT EXISTS (SELECT 1 FROM dbo.AsignacionesChofer x WHERE x.EstadoOrigenId = dbo.EstadosEnvio.EstadoEnvioId);
            SELECT 0;
            """);
        return sesion;
    }

    private sealed class Sesion(SqlConnection conexion, SqlTransaction transaccion) : IAsyncDisposable
    {
        /// <summary>El script tal cual, por lotes (GO), dentro de la transacción de la prueba.</summary>
        public async Task EjecutarScriptAsync()
        {
            var texto = await File.ReadAllTextAsync(RutaDelScript());
            foreach (var lote in Lotes().Split(texto).Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                await using var cmd = new SqlCommand(lote, conexion, transaccion) { CommandTimeout = 120 };
                await cmd.ExecuteNonQueryAsync();
            }
        }

        public async Task<int> ContarAsync(string sql)
        {
            await using var cmd = new SqlCommand(sql, conexion, transaccion);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }

        public async Task<(string Nombre, bool EsFinal, bool Activo)> EstadoAsync(string codigo)
        {
            await using var cmd = new SqlCommand(
                "SELECT Nombre, EsFinal, Activo FROM dbo.EstadosEnvio WHERE Codigo = @codigo", conexion, transaccion);
            cmd.Parameters.AddWithValue("@codigo", codigo);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync(), $"No existe el estado {codigo}.");
            return (r.GetString(0), r.GetBoolean(1), r.GetBoolean(2));
        }

        public async Task<bool> TransicionActivaAsync(string origen, string destino)
        {
            await using var cmd = new SqlCommand("""
                SELECT COUNT(*) FROM dbo.TransicionesEstadoEnvio t
                JOIN dbo.EstadosEnvio o ON o.EstadoEnvioId = t.EstadoOrigenId
                JOIN dbo.EstadosEnvio d ON d.EstadoEnvioId = t.EstadoDestinoId
                WHERE o.Codigo = @origen AND d.Codigo = @destino AND t.Activo = 1
                """, conexion, transaccion);
            cmd.Parameters.AddWithValue("@origen", origen);
            cmd.Parameters.AddWithValue("@destino", destino);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
        }

        public async Task<(int Valor, string Unidad, int Minimo, int Maximo)> ParametroAsync(string codigo)
        {
            await using var cmd = new SqlCommand(
                "SELECT Valor, Unidad, Minimo, Maximo FROM dbo.ParametrosSistema WHERE Codigo = @codigo", conexion, transaccion);
            cmd.Parameters.AddWithValue("@codigo", codigo);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync(), $"No existe el parámetro {codigo}.");
            return (r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3));
        }

        public async ValueTask DisposeAsync()
        {
            if (transaccion.Connection is not null) await transaccion.RollbackAsync();
            await transaccion.DisposeAsync();
            await conexion.DisposeAsync();
        }
    }

    // Desde la ubicación de este archivo fuente: las pruebas pueden compilarse fuera del repo.
    private static string RutaDelScript([System.Runtime.CompilerServices.CallerFilePath] string fuente = "")
    {
        for (var dir = new FileInfo(fuente).Directory; dir is not null; dir = dir.Parent)
        {
            var ruta = Path.Combine(dir.FullName, "Database", "Migrations", Script);
            if (File.Exists(ruta)) return ruta;
        }
        throw new FileNotFoundException($"No se encontró Database/Migrations/{Script} subiendo desde {fuente}.");
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Lotes();
}
