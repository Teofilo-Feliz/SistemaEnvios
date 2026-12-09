namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// Pruebas que ejecutan scripts de migración (DDL) en la base compartida de SISTEMAENVIOS_TEST_SQL.
/// Corren solas: en paralelo con las demás pruebas de SQL Server, el cambio de esquema dentro de
/// su transacción y las consultas de las otras se bloqueaban entre sí (interbloqueos).
/// </summary>
[CollectionDefinition(Nombre, DisableParallelization = true)]
public sealed class EsquemaSqlServer
{
    public const string Nombre = "Esquema SQL Server";
}
