using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SistemaEnvios.Application.Security;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El rol de Trámite y Archivo de AuthManager (20261127_RolTramiteArchivo.sql): resuelve al perfil
/// 6 y solo puede abrir la vista de traslados. Si el script no corrió, quien tenga el rol entra y no
/// ve nada. Corre el script tal cual dentro de una transacción que se revierte.
/// </summary>
public sealed partial class AccesoTramiteSqlServerTests
{
    private const string Script = "20261127_RolTramiteArchivo.sql";
    private const string RolDelToken = "Tramite y Archivo";

    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    [SkippableFact]
    public async Task RolTramite_MapeaPerfil6()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();

        Assert.Equal(6, await s.ContarAsync(
            "SELECT Perfil FROM dbo.PerfilesPorPosicion WHERE Posicion = @rol", RolDelToken));
        // El CHECK quedó ampliado: admite el 6 sin perder los anteriores.
        var check = await s.TextoAsync(
            "SELECT definition FROM sys.check_constraints WHERE name = N'CK_PerfilPosicion_Perfil'");
        foreach (var perfil in new[] { "1", "2", "3", "4", "5", "6" })
            Assert.Contains(perfil, check);
    }

    [SkippableFact]
    public async Task RolTramite_SoloPermisoTraslado()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();

        Assert.Equal(1, await s.ContarAsync(
            "SELECT COUNT(*) FROM dbo.PermisosPorPosicion WHERE Posicion = @rol", RolDelToken));
        Assert.Equal(PermissionNames.TramiteTraslado, await s.TextoAsync(
            "SELECT Permiso FROM dbo.PermisosPorPosicion WHERE Posicion = @rol", RolDelToken));
    }

    [SkippableFact]
    public async Task RolTramite_DosVeces_NoDuplica()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();

        await s.EjecutarScriptAsync();
        var perfiles = await s.ContarAsync("SELECT COUNT(*) FROM dbo.PerfilesPorPosicion");
        var permisos = await s.ContarAsync("SELECT COUNT(*) FROM dbo.PermisosPorPosicion");
        await s.EjecutarScriptAsync();

        Assert.Equal(perfiles, await s.ContarAsync("SELECT COUNT(*) FROM dbo.PerfilesPorPosicion"));
        Assert.Equal(permisos, await s.ContarAsync("SELECT COUNT(*) FROM dbo.PermisosPorPosicion"));
        Assert.Equal(1, await s.ContarAsync(
            "SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_PerfilPosicion_Perfil'"));
    }

    // --- Sesión: una conexión y una transacción que se revierte al final ---

    private static async Task<Sesion> SesionAsync()
    {
        var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();
        var sesion = new Sesion(conexion, transaccion);
        // Como está producción antes de migrar: sin el rol y con el CHECK hasta el 5. Una base
        // recreada desde SistemaEnviosDB.sql ya trae las dos cosas. El CHECK solo se estrecha si
        // ninguna otra fila usa el 6; si la hubiera, la prueba igual valida el mapeo y el permiso.
        await sesion.ContarAsync("""
            DELETE FROM dbo.PermisosPorPosicion WHERE Posicion = @rol;
            DELETE FROM dbo.PerfilesPorPosicion WHERE Posicion = @rol;
            IF NOT EXISTS (SELECT 1 FROM dbo.PerfilesPorPosicion WHERE Perfil = 6)
            BEGIN
                ALTER TABLE dbo.PerfilesPorPosicion DROP CONSTRAINT CK_PerfilPosicion_Perfil;
                ALTER TABLE dbo.PerfilesPorPosicion ADD CONSTRAINT CK_PerfilPosicion_Perfil
                    CHECK (Perfil IN (1, 2, 3, 4, 5));
            END
            SELECT 0;
            """, RolDelToken);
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

        public async Task<int> ContarAsync(string sql, string? rol = null) =>
            Convert.ToInt32(await EscalarAsync(sql, rol));

        public async Task<string> TextoAsync(string sql, string? rol = null) =>
            Convert.ToString(await EscalarAsync(sql, rol)) ?? "";

        private async Task<object?> EscalarAsync(string sql, string? rol)
        {
            await using var cmd = new SqlCommand(sql, conexion, transaccion);
            if (rol is not null) cmd.Parameters.AddWithValue("@rol", rol);
            return await cmd.ExecuteScalarAsync();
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
