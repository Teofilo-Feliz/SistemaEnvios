using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Integracion;

/// <summary>
/// La máquina de estados vive en datos, no en código, así que ninguna prueba unitaria la
/// protege: al recrear la base desde el script se puede perder un cambio de flujo y todo sigue
/// compilando y en verde hasta que alguien pulsa un botón. Ya pasó dos veces.
///
/// Esto fija el contrato: las transiciones que el código necesita tienen que estar activas, y
/// las que se retiraron no pueden volver.
/// </summary>
public sealed class MaquinaEstadosSqlServerTests
{
    private static string? Cadena => Environment.GetEnvironmentVariable("SISTEMAENVIOS_TEST_SQL");

    /// <summary>
    /// Interno filial → Tecnología. La entrega es al chofer con QR (bloque de custodia, abajo).
    /// </summary>
    public static TheoryData<string, string> Requeridas
    {
        get
        {
            var datos = new TheoryData<string, string>();
            datos.Add(EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoPorTransportacion);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologia);
            // Privado: no pasa por Transportación y conserva espera y revisión.
            datos.Add(EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.DespachadoTransportePrivado);
            datos.Add(EstadoEnvioCodigos.DespachadoTransportePrivado, EstadoEnvioCodigos.EnTransito);
            datos.Add(EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.EnEsperaDeTecnologia);
            datos.Add(EstadoEnvioCodigos.EnEsperaDeTecnologia, EstadoEnvioCodigos.EnProcesoDeRevision);
            datos.Add(EstadoEnvioCodigos.EnProcesoDeRevision, EstadoEnvioCodigos.RecibidoPorTecnologia);
            // Tecnología → filial: Transportación entrega al chofer con QR; la filial puede recibir
            // desde tránsito si el chofer no marcó la entrega.
            datos.Add(EstadoEnvioCodigos.EnPreparacionTecnologia, EstadoEnvioCodigos.DespachadoPorTecnologia);
            datos.Add(EstadoEnvioCodigos.DespachadoPorTecnologia, EstadoEnvioCodigos.EnTransportacion);
            datos.Add(EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilial);
            // Recibir con incidencia es un desenlace propio, no una variante del recibido.
            datos.Add(EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);
            datos.Add(EstadoEnvioCodigos.EnProcesoDeRevision, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);
            // Custodia por chofer (20261105_CustodiaChofer.sql). Quien tiene el envío se lo entrega
            // al chofer; el chofer confirma y sale a ruta; rechazo o vencimiento vuelven al origen.
            datos.Add(EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EntregadoAChofer);
            datos.Add(EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.EntregadoAChofer);
            datos.Add(EstadoEnvioCodigos.IncidenciaEnTransportacion, EstadoEnvioCodigos.EntregadoAChofer);
            datos.Add(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.RecibidoPorChofer);
            datos.Add(EstadoEnvioCodigos.RecibidoPorChofer, EstadoEnvioCodigos.EnTransito);
            datos.Add(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EnFilial);
            datos.Add(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EnTransportacion);
            datos.Add(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.IncidenciaEnTransportacion);
            datos.Add(EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.PendienteRecepcionFilial);
            datos.Add(EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.RecibidoEnFilial);
            datos.Add(EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia);
            // Deshacer un "entregué en la filial" marcado por error (Transportación).
            datos.Add(EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.EnTransito);
            // Trámite y Archivo (20261127_TramiteArchivo.sql): recoge en Transportación y entrega
            // en Tecnología, que verifica; Tecnología también recibe si Trámite no marcó la
            // entrega. RECIBIDO_TRANSPORTACION -> RECIBIDO_TECNOLOGIA(_INCIDENCIA), arriba, sigue
            // como respaldo con motivo.
            datos.Add(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia);
            datos.Add(EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologia);
            datos.Add(EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologia);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia);
            return datos;
        }
    }

    /// <summary>Pasos que se retiraron por no representar ninguna decisión real.</summary>
    public static TheoryData<string, string> Retiradas
    {
        get
        {
            var datos = new TheoryData<string, string>();
            datos.Add(EstadoEnvioCodigos.EntregadoATransportacion, EstadoEnvioCodigos.EnProcesoConfirmacionTransportacion);
            datos.Add(EstadoEnvioCodigos.EnProcesoConfirmacionTransportacion, EstadoEnvioCodigos.ConfirmadoPorTransportacion);
            datos.Add(EstadoEnvioCodigos.ConfirmadoPorTransportacion, EstadoEnvioCodigos.EnTransito);
            datos.Add(EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.EnEsperaDeTecnologia);
            datos.Add(EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.TransporteAsignado);
            datos.Add(EstadoEnvioCodigos.TransporteAsignado, EstadoEnvioCodigos.DespachadoPorTransportacion);
            datos.Add(EstadoEnvioCodigos.DespachadoPorTransportacion, EstadoEnvioCodigos.EnTransito);
            // EN_TRANSITO -> PENDIENTE_RECEPCION_FILIAL -> RECIBIDO_FILIAL estuvieron aquí y
            // volvieron con la custodia por chofer: ahora el chofer deja el envío y la filial lo
            // verifica, dos actos de dos personas. Están en Requeridas.
            datos.Add(EstadoEnvioCodigos.RecibidoEnFilial, EstadoEnvioCodigos.RecepcionValidadaEnFilial);
            // Reemplazadas por la entrega al chofer con QR (20261106_CustodiaChofer_Activar.sql).
            datos.Add(EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EntregadoATransportacion);
            datos.Add(EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.EnTransito);
            // El flujo anterior, retirado al migrar los envíos en curso
            // (20261106_CustodiaChofer_EnviosEnCurso.sql).
            datos.Add(EstadoEnvioCodigos.EntregadoATransportacion, EstadoEnvioCodigos.EnTransito);
            return datos;
        }
    }

    [SkippableTheory]
    [MemberData(nameof(Requeridas))]
    public async Task LaTransicionQueElFlujoNecesitaEstaActiva(string origen, string destino)
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        Assert.True(await ExisteAsync(origen, destino), $"Falta la transición {origen} → {destino}.");
    }

    [SkippableTheory]
    [MemberData(nameof(Retiradas))]
    public async Task LaTransicionRetiradaNoVuelveAlFlujo(string origen, string destino)
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        Assert.False(await ExisteAsync(origen, destino), $"La transición {origen} → {destino} volvió al flujo.");
    }

    [SkippableFact]
    public async Task RecibidoEnFilialCierraElFlujoHaciaLaFilial()
    {
        Skip.If(string.IsNullOrWhiteSpace(Cadena), "Defina SISTEMAENVIOS_TEST_SQL para ejecutar contra SQL Server.");
        await using var db = Contexto();

        var estado = await db.EstadosEnvio.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codigo == EstadoEnvioCodigos.RecibidoEnFilial);

        Assert.NotNull(estado);
        Assert.True(estado!.Activo, "RECIBIDO_FILIAL debe estar activo.");
        Assert.True(estado.EsFinal, "RECIBIDO_FILIAL debe ser final: es el cierre del flujo hacia filial.");
    }

    private static async Task<bool> ExisteAsync(string origen, string destino)
    {
        await using var db = Contexto();
        return await db.TransicionesEstadoEnvio.AsNoTracking()
            .AnyAsync(t => t.Activo
                           && db.EstadosEnvio.Any(o => o.EstadoEnvioId == t.EstadoOrigenId && o.Codigo == origen)
                           && db.EstadosEnvio.Any(d => d.EstadoEnvioId == t.EstadoDestinoId && d.Codigo == destino));
    }

    private static SistemaEnviosDbContext Contexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>().UseSqlServer(Cadena).AddInterceptors(new SelloNombreEstadoInterceptor()).Options);
}
