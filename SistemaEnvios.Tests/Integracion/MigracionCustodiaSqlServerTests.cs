using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// El script que pasa los envíos en curso a la custodia por chofer (Fase 7). Corre contra SQL
/// Server dentro de una transacción que se revierte: siembra, ejecuta el script tal cual está en
/// Database/Migrations, comprueba y no deja nada.
/// </summary>
[Collection(EsquemaSqlServer.Nombre)]
public sealed partial class MigracionCustodiaSqlServerTests
{
    private const string Script = "20261106_CustodiaChofer_EnviosEnCurso.sql";

    /// <summary>
    /// Vino después y agregó HistorialesEstadoEnvio.NombreEstado NOT NULL, que el script de arriba
    /// no llena (ya se aplicó y no se edita). Se corre detrás, como en el despliegue real.
    /// </summary>
    private const string ScriptNombresEstados = "20261209_NombresEstados.sql";

    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    [SkippableFact]
    public async Task EntregadoATransportacion_PasaAEntregadoAlChofer_ConAsignacionPendiente()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        var envio = await s.EnvioAsync("ENTREGADO_TRANSPORTACION", conChofer: true);

        await s.EjecutarScriptAsync();

        Assert.Equal("ENTREGADO_CHOFER", await s.EstadoAsync(envio));
        var (resultado, tipo, origen, activa) = await s.AsignacionAsync(envio);
        Assert.Equal(1, resultado);             // Pendiente: el chofer confirma con el QR
        Assert.Null(tipo);
        Assert.Equal("EN_FILIAL", origen);      // si rechaza o vence, vuelve a la filial
        Assert.True(activa);
        Assert.Equal("ENTREGA_A_CHOFER", await s.EventoAsync(envio));
        Assert.Equal("Migración a custodia por chofer.", await s.UltimoHistorialAsync(envio));
        // El movimiento que dejó el script viejo quedó con el nombre de su estado (20261209).
        Assert.Equal(await s.NombreDelEstadoAsync("ENTREGADO_CHOFER"), await s.NombreUltimoHistorialAsync(envio));
    }

    [SkippableFact]
    public async Task EnTransito_SigueEnTransito_ConAsignacionConfirmadaManual()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        var ida = await s.EnvioAsync("EN_TRANSITO", conChofer: true);
        var vuelta = await s.EnvioAsync("INCIDENCIA_TRANSPORTACION", conChofer: true, haciaFilial: true);

        await s.EjecutarScriptAsync();

        Assert.Equal("EN_TRANSITO", await s.EstadoAsync(ida));
        Assert.Equal((2, (byte?)2, "EN_FILIAL", true), await s.AsignacionAsync(ida));
        Assert.Equal((2, (byte?)2, "EN_TRANSPORTACION", true), await s.AsignacionAsync(vuelta));
        Assert.Equal("CONFIRMACION_MANUAL", await s.EventoAsync(ida));
    }

    [SkippableFact]
    public async Task EjecutarDosVeces_NoDuplica()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        var entregado = await s.EnvioAsync("ENTREGADO_TRANSPORTACION", conChofer: true);
        var enCamino = await s.EnvioAsync("EN_TRANSITO", conChofer: true);

        await s.EjecutarScriptAsync();
        var asignaciones = await s.ContarAsync("SELECT COUNT(*) FROM dbo.AsignacionesChofer");
        var eventos = await s.ContarAsync("SELECT COUNT(*) FROM dbo.EventosCustodia");
        await s.EjecutarScriptAsync();

        Assert.Equal(asignaciones, await s.ContarAsync("SELECT COUNT(*) FROM dbo.AsignacionesChofer"));
        Assert.Equal(eventos, await s.ContarAsync("SELECT COUNT(*) FROM dbo.EventosCustodia"));
        Assert.Equal(1, await s.ContarAsync($"SELECT COUNT(*) FROM dbo.AsignacionesChofer WHERE EnvioId = {entregado}"));
        Assert.Equal(1, await s.ContarAsync($"SELECT COUNT(*) FROM dbo.AsignacionesChofer WHERE EnvioId = {enCamino}"));
    }

    [SkippableFact]
    public async Task SinEnviosPendientes_RetiraElEstadoYSuTransicion()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        await s.EnvioAsync("ENTREGADO_TRANSPORTACION", conChofer: true);

        await s.EjecutarScriptAsync();

        Assert.Equal(0, await s.ContarAsync("SELECT CAST(Activo AS INT) FROM dbo.EstadosEnvio WHERE Codigo = N'ENTREGADO_TRANSPORTACION'"));
        Assert.Equal(0, await s.ContarAsync("""
            SELECT COUNT(*) FROM dbo.TransicionesEstadoEnvio t
            JOIN dbo.EstadosEnvio o ON o.EstadoEnvioId = t.EstadoOrigenId
            WHERE o.Codigo = N'ENTREGADO_TRANSPORTACION' AND t.Activo = 1
            """));
    }

    // Sin chofer no se puede migrar: no se inventa un responsable. Queda donde estaba, y el
    // estado viejo no se retira mientras haya un envío en él (se quedaría sin salida).
    [SkippableFact]
    public async Task EnvioSinChofer_NoSeMigra_YElEstadoNoSeRetira()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        var sinChofer = await s.EnvioAsync("ENTREGADO_TRANSPORTACION", conChofer: false);

        await s.EjecutarScriptAsync();

        Assert.Equal("ENTREGADO_TRANSPORTACION", await s.EstadoAsync(sinChofer));
        Assert.Equal(0, await s.ContarAsync($"SELECT COUNT(*) FROM dbo.AsignacionesChofer WHERE EnvioId = {sinChofer}"));
        Assert.Equal(1, await s.ContarAsync("SELECT CAST(Activo AS INT) FROM dbo.EstadosEnvio WHERE Codigo = N'ENTREGADO_TRANSPORTACION'"));
    }

    // Un chofer inactivo no puede confirmar ni ser confirmado en su nombre: entregarle el envío
    // lo dejaría sin salida. Queda para revisión manual, como el que no tiene chofer.
    [SkippableFact]
    public async Task EntregadoAChoferInactivo_NoSeMigra()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var s = await SesionAsync();
        var envio = await s.EnvioAsync("ENTREGADO_TRANSPORTACION", conChofer: true);
        await s.ContarAsync("UPDATE dbo.ChoferesInternos SET Activo = 0 WHERE NombreCompleto = N'Chofer de migración'; SELECT 0;");

        await s.EjecutarScriptAsync();

        Assert.Equal("ENTREGADO_TRANSPORTACION", await s.EstadoAsync(envio));
        Assert.Equal(0, await s.ContarAsync($"SELECT COUNT(*) FROM dbo.AsignacionesChofer WHERE EnvioId = {envio}"));
    }

    // --- Sesión: una conexión y una transacción que se revierte al final ---

    private static async Task<Sesion> SesionAsync()
    {
        var conexion = new SqlConnection(Cadena);
        await conexion.OpenAsync();
        var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync();
        var sesion = new Sesion(conexion, transaccion);
        // Como está producción antes de migrar: el estado viejo y su salida a tránsito, activos.
        // Una base recreada desde SistemaEnviosDB.sql ya los trae retirados.
        await sesion.ContarAsync("""
            DECLARE @viejo INT = (SELECT EstadoEnvioId FROM dbo.EstadosEnvio WHERE Codigo = N'ENTREGADO_TRANSPORTACION');
            DECLARE @transito INT = (SELECT EstadoEnvioId FROM dbo.EstadosEnvio WHERE Codigo = N'EN_TRANSITO');
            UPDATE dbo.EstadosEnvio SET Activo = 1 WHERE EstadoEnvioId = @viejo;
            UPDATE dbo.TransicionesEstadoEnvio SET Activo = 1 WHERE EstadoOrigenId = @viejo AND EstadoDestinoId = @transito;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.TransicionesEstadoEnvio (EstadoOrigenId, EstadoDestinoId, Activo) VALUES (@viejo, @transito, 1);
            SELECT 0;
            """);
        return sesion;
    }

    private sealed class Sesion(SqlConnection conexion, SqlTransaction transaccion) : IAsyncDisposable
    {
        private int? _chofer;

        public async Task<int> EnvioAsync(string estado, bool conChofer, bool haciaFilial = false)
        {
            _chofer ??= await ContarAsync("""
                INSERT INTO dbo.ChoferesInternos (NombreCompleto, NumeroEmpleado, Activo)
                OUTPUT INSERTED.ChoferInternoId
                VALUES (N'Chofer de migración', N'MIG-' + LEFT(CONVERT(NVARCHAR(36), NEWID()), 8), 1);
                """);
            var envio = await ContarAsync($"""
                DECLARE @filial INT = (SELECT TOP (1) UbicacionId FROM dbo.Ubicaciones WHERE FilialExternaId IS NOT NULL ORDER BY UbicacionId);
                DECLARE @tec INT = (SELECT TOP (1) UbicacionId FROM dbo.Ubicaciones WHERE FilialExternaId IS NULL ORDER BY UbicacionId);
                INSERT INTO dbo.Envios (UbicacionOrigenId, UbicacionDestinoId, EstadoEnvioId, Direccion, UsuarioSolicitanteId)
                OUTPUT INSERTED.EnvioId
                SELECT {(haciaFilial ? "@tec, @filial" : "@filial, @tec")}, EstadoEnvioId, {(haciaFilial ? 2 : 1)}, NEWID()
                FROM dbo.EstadosEnvio WHERE Codigo = N'{estado}';
                """);
            var transporte = await ContarAsync($"""
                INSERT INTO dbo.Transportes (EnvioId, TipoTransporteId)
                OUTPUT INSERTED.TransporteId
                SELECT {envio}, TipoTransporteId FROM dbo.TiposTransporte WHERE Estrategia = 1;
                """);
            if (conChofer)
                await ContarAsync($"""
                    INSERT INTO dbo.TransportesInternos (TransporteId, ChoferInternoId, NombreChoferAlMomento, NumeroEmpleadoAlMomento, FechaEntregaTransportacion)
                    VALUES ({transporte}, {_chofer}, N'Chofer de migración', N'MIG', SYSUTCDATETIME());
                    SELECT 0;
                    """);
            return envio;
        }

        /// <summary>
        /// El script tal cual, por lotes (GO), dentro de la transacción de la prueba. Como cuando se
        /// aplicó: sobre una base que todavía no exigía NombreEstado (si la columna ya es NOT NULL,
        /// se afloja dentro de la transacción) y seguido de 20261209_NombresEstados.sql, que llena
        /// lo que haya quedado vacío y la vuelve a dejar NOT NULL.
        /// </summary>
        public async Task EjecutarScriptAsync()
        {
            await ContarAsync("""
                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.HistorialesEstadoEnvio')
                                                       AND name = N'NombreEstado' AND is_nullable = 0)
                    ALTER TABLE dbo.HistorialesEstadoEnvio ALTER COLUMN NombreEstado NVARCHAR(100) NULL;
                SELECT 0;
                """);
            await EjecutarAsync(Script);
            await EjecutarAsync(ScriptNombresEstados);
        }

        private async Task EjecutarAsync(string script)
        {
            var texto = await File.ReadAllTextAsync(RutaDelScript(script));
            foreach (var lote in Lotes().Split(texto).Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                await using var cmd = new SqlCommand(lote, conexion, transaccion) { CommandTimeout = 120 };
                await cmd.ExecuteNonQueryAsync();
            }
        }

        /// <summary>El nombre que quedó sellado en el último movimiento del envío.</summary>
        public async Task<string?> NombreUltimoHistorialAsync(int envio) =>
            (string?)await Escalar($"SELECT TOP (1) NombreEstado FROM dbo.HistorialesEstadoEnvio WHERE EnvioId = {envio} ORDER BY HistorialEstadoEnvioId DESC");

        public async Task<string?> NombreDelEstadoAsync(string codigo) =>
            (string?)await Escalar($"SELECT Nombre FROM dbo.EstadosEnvio WHERE Codigo = N'{codigo}'");

        public async Task<int> ContarAsync(string sql)
        {
            await using var cmd = new SqlCommand(sql, conexion, transaccion);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }

        public async Task<string> EstadoAsync(int envio) => (string)(await Escalar($"""
            SELECT e.Codigo FROM dbo.Envios v JOIN dbo.EstadosEnvio e ON e.EstadoEnvioId = v.EstadoEnvioId WHERE v.EnvioId = {envio}
            """))!;

        public async Task<(int Resultado, byte? Tipo, string Origen, bool Activa)> AsignacionAsync(int envio)
        {
            await using var cmd = new SqlCommand($"""
                SELECT a.Resultado, a.TipoConfirmacion, e.Codigo, a.Activa
                FROM dbo.AsignacionesChofer a JOIN dbo.EstadosEnvio e ON e.EstadoEnvioId = a.EstadoOrigenId
                WHERE a.EnvioId = {envio}
                """, conexion, transaccion);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync(), "El envío no tiene asignación.");
            return (r.GetByte(0), r.IsDBNull(1) ? null : r.GetByte(1), r.GetString(2), r.GetBoolean(3));
        }

        public async Task<string?> EventoAsync(int envio) =>
            (string?)await Escalar($"SELECT TOP (1) Tipo FROM dbo.EventosCustodia WHERE EnvioId = {envio} ORDER BY EventoCustodiaId DESC");

        public async Task<string?> UltimoHistorialAsync(int envio) =>
            (string?)await Escalar($"SELECT TOP (1) Observaciones FROM dbo.HistorialesEstadoEnvio WHERE EnvioId = {envio} ORDER BY HistorialEstadoEnvioId DESC");

        private async Task<object?> Escalar(string sql)
        {
            await using var cmd = new SqlCommand(sql, conexion, transaccion);
            var valor = await cmd.ExecuteScalarAsync();
            return valor is DBNull ? null : valor;
        }

        public async ValueTask DisposeAsync()
        {
            if (transaccion.Connection is not null) await transaccion.RollbackAsync();
            await transaccion.DisposeAsync();
            await conexion.DisposeAsync();
        }
    }

    // Desde la ubicación de este archivo fuente: las pruebas pueden compilarse fuera del repo.
    private static string RutaDelScript(string script, [System.Runtime.CompilerServices.CallerFilePath] string fuente = "")
    {
        for (var dir = new FileInfo(fuente).Directory; dir is not null; dir = dir.Parent)
        {
            var ruta = Path.Combine(dir.FullName, "Database", "Migrations", script);
            if (File.Exists(ruta)) return ruta;
        }
        throw new FileNotFoundException($"No se encontró Database/Migrations/{script} subiendo desde {fuente}.");
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Lotes();
}
