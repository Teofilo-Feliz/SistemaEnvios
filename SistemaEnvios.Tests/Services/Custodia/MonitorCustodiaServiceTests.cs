using System.Text;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using SistemaEnvios.Tests.Security;
using SistemaEnvios.Tests.Services.Configuracion;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Monitor de custodia (fase 6): qué pasó con la custodia de los envíos, filtrado por el alcance
/// de quien mira, exportable a CSV, y la línea de tiempo de cada envío.
/// </summary>
public sealed class MonitorCustodiaServiceTests
{
    // 2026-11-06 a las 23:30 en República Dominicana (UTC−4).
    private static readonly DateTime AhoraUtc = new(2026, 11, 7, 3, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime HoyRd = new(2026, 11, 6);

    [Fact]
    public async Task Eventos_FiltraPorTipoYFecha()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-2));
        await EventoAsync(db, envio, TiposEventoCustodia.EscaneoNoAutorizado, AhoraUtc.AddHours(-1));
        await EventoAsync(db, envio, TiposEventoCustodia.EscaneoNoAutorizado, AhoraUtc.AddDays(-10));

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            Desde = HoyRd.AddDays(-1), Hasta = HoyRd, Tipo = TiposEventoCustodia.EscaneoNoAutorizado
        });

        Assert.True(r.IsSuccess, r.Error);
        var fila = Assert.Single(r.Value!.Items);
        Assert.Equal("Intento de escaneo no autorizado", fila.Titulo);
        Assert.Equal(envio.NumeroEnvio, fila.NumeroEnvio);
    }

    [Fact]
    public async Task Eventos_PorDefecto_UltimosSieteDias_IncluyeHoyHastaMedianocheRd()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddMinutes(-5)); // 23:25 RD de hoy
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddDays(-9));

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Single(r.Value!.Items);
    }

    [Fact]
    public async Task Eventos_PorDefecto_UsaLosDiasConfigurados()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddMinutes(-5)); // hoy
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddDays(-2));    // anteayer
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, AhoraUtc.AddDays(-9));

        // Configuración → Límites de operación: 2 días (ayer y hoy).
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto, 2);
        Assert.Single((await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest())).Value!.Items);

        // 30 días: entran los tres.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto, 30);
        Assert.Equal(3, (await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest())).Value!.Items.Count);

        // Con fechas en la consulta, el valor por omisión no cuenta.
        var conFechas = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            Desde = HoyRd.AddDays(-2), Hasta = HoyRd
        });
        Assert.Equal(2, conFechas.Value!.Items.Count);
    }

    [Fact]
    public async Task Eventos_RangoMayorA92Dias_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            Desde = HoyRd.AddDays(-93), Hasta = HoyRd
        });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("El rango máximo es de 92 días.", r.Error);
    }

    [Fact]
    public async Task Eventos_DesdeDespuesDeHasta_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            Desde = HoyRd, Hasta = HoyRd.AddDays(-1)
        });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task Eventos_FilialSoloVeLosSuyos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var suyo = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var ajeno = await EnvioDeOtraFilialAsync(e);
        await EventoAsync(db, suyo, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1));
        await EventoAsync(db, ajeno, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1));

        var r = await Monitor(db, Filial()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Equal(suyo.EnvioId, Assert.Single(r.Value!.Items).EnvioId);
    }

    [Fact]
    public async Task Eventos_FilialFiltraOtraFilial_Vacio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var suyo = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var ajeno = await EnvioDeOtraFilialAsync(e);
        await EventoAsync(db, suyo, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1));
        await EventoAsync(db, ajeno, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1));

        var r = await Monitor(db, Filial()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            UbicacionId = ajeno.UbicacionOrigenId
        });

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.Items);
    }

    [Fact]
    public async Task Eventos_FiltraPorFilialChoferYNumero()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var otro = await EnvioDeOtraFilialAsync(e);
        await EventoAsync(db, uno, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1), chofer: e.Chofer);
        await EventoAsync(db, otro, TiposEventoCustodia.Escaneo, AhoraUtc.AddHours(-1), chofer: e.OtroChofer);
        var monitor = Monitor(db, Transportacion());

        var porFilial = await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest { UbicacionId = otro.UbicacionOrigenId });
        var porChofer = await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest { ChoferInternoId = e.Chofer.ChoferInternoId });
        var porNumero = await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest { NumeroEnvio = otro.NumeroEnvio[^4..] });

        Assert.Equal(otro.EnvioId, Assert.Single(porFilial.Value!.Items).EnvioId);
        Assert.Equal("Ramón Castillo", Assert.Single(porChofer.Value!.Items).NombreChofer);
        Assert.Equal(otro.EnvioId, Assert.Single(porNumero.Value!.Items).EnvioId);
    }

    // Transportación audita lo que custodió, aunque el envío ya haya llegado y no esté en su bandeja.
    [Fact]
    public async Task Eventos_Transportacion_VeLosDeEnviosYaRecibidos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var llegado = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);
        await EventoAsync(db, llegado, TiposEventoCustodia.Confirmacion, AhoraUtc.AddHours(-3));

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Single(r.Value!.Items);
    }

    [Fact]
    public async Task Eventos_SinUsuario_MuestraSistema()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.QrVencido, AhoraUtc.AddHours(-1), usuario: null);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Equal("Sistema", Assert.Single(r.Value!.Items).Usuario);
    }

    [Fact]
    public async Task Eventos_UsuarioConocido_MuestraSuNombre()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        db.UsuariosReferencia.Add(new UsuarioReferencia { UsuarioExternoId = EscenarioCustodia.UsuarioFilial, NombreCompleto = "Ana Filial", Activo = true });
        await EventoAsync(db, envio, TiposEventoCustodia.EntregaAChofer, AhoraUtc.AddHours(-1), usuario: EscenarioCustodia.UsuarioFilial);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Equal("Ana Filial", Assert.Single(r.Value!.Items).Usuario);
    }

    [Fact]
    public async Task Eventos_UsuarioDesconocido_MuestraIdentificador()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var extrano = Guid.Parse("abcdef12-3456-4000-8000-000000000099");
        await EventoAsync(db, envio, TiposEventoCustodia.EscaneoNoAutorizado, AhoraUtc.AddHours(-1), usuario: extrano);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest());

        Assert.Equal("Usuario abcdef12", Assert.Single(r.Value!.Items).Usuario);
    }

    [Fact]
    public async Task Monitor_Chofer_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        var monitor = Monitor(db, ChoferRamon());

        Assert.Equal(ErrorType.Forbidden, (await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest())).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await monitor.ObtenerIndicadoresAsync()).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await monitor.ExportarAsync(new ConsultarEventosCustodiaRequest())).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await monitor.ObtenerLineaDeTiempoAsync(envio.EnvioId)).ErrorType);
    }

    [Fact]
    public async Task Indicadores_CuentaEscaneadosSinConfirmarYNoAutorizadosDeHoy()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var escaneado = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, escaneado, e.Chofer, activa: true);
        a.FechaPrimerEscaneo = AhoraUtc.AddMinutes(-40);
        var sinEscanear = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await AlcancePerfilChoferTests.AsignarAsync(e, sinEscanear, e.Chofer, activa: true);
        await db.SaveChangesAsync();
        // Hoy en RD empieza el 2026-11-06 a las 04:00 UTC.
        await EventoAsync(db, escaneado, TiposEventoCustodia.EscaneoNoAutorizado, new DateTime(2026, 11, 6, 4, 30, 0, DateTimeKind.Utc));
        await EventoAsync(db, escaneado, TiposEventoCustodia.EscaneoNoAutorizado, new DateTime(2026, 11, 6, 3, 0, 0, DateTimeKind.Utc));
        await EventoAsync(db, escaneado, TiposEventoCustodia.RetiroDeclarado, new DateTime(2026, 11, 7, 3, 0, 0, DateTimeKind.Utc));

        var r = await Monitor(db, Transportacion()).ObtenerIndicadoresAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(1, r.Value!.EscaneadosSinConfirmar);
        Assert.Equal(1, r.Value.IntentosNoAutorizadosHoy);
        Assert.Equal(1, r.Value.RetirosDeclaradosHoy);
    }

    [Fact]
    public async Task Indicadores_ChoferesConEnviosASuCargo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EnCaminoAsync(e);
        await EnCaminoAsync(e);
        await EventoAsync(db, uno, TiposEventoCustodia.Confirmacion, AhoraUtc.AddHours(-2), chofer: e.Chofer);

        var r = await Monitor(db, Transportacion()).ObtenerIndicadoresAsync();

        var chofer = Assert.Single(r.Value!.Choferes);
        Assert.Equal("Ramón Castillo", chofer.NombreCompleto);
        Assert.Equal(2, chofer.Envios);
        Assert.Equal(AhoraUtc.AddHours(-2), chofer.UltimoEvento);
    }

    [Fact]
    public async Task Indicadores_AlertasAbiertas_SonLasDeLaCampana()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e);
        await Choferes(db, ChoferRamon()).ReportarIncidenciaAsync(envio.EnvioId,
            new ReportarIncidenciaRequest { Tipo = TiposIncidencia.Averia, Descripcion = "Goma." }, Flota);
        db.ChangeTracker.Clear();

        var r = await Monitor(db, Transportacion()).ObtenerIndicadoresAsync();

        Assert.Equal(1, r.Value!.AlertasAbiertas);
    }

    [Fact]
    public async Task Indicadores_Filial_SoloCuentaLoSuyo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ajeno = await EnvioDeOtraFilialAsync(e);
        await EventoAsync(db, ajeno, TiposEventoCustodia.EscaneoNoAutorizado, AhoraUtc.AddHours(-1));

        var r = await Monitor(db, Filial()).ObtenerIndicadoresAsync();

        Assert.Equal(0, r.Value!.IntentosNoAutorizadosHoy);
    }

    [Fact]
    public async Task Exportar_EscapaComillasComasYSaltos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.Rechazo, AhoraUtc.AddHours(-1),
            observaciones: "Dijo \"no\", y se fue\nsin firmar", chofer: e.Chofer);

        var r = await Monitor(db, Transportacion()).ExportarAsync(new ConsultarEventosCustodiaRequest());

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("custodia_2026-10-31_2026-11-06.csv", r.Value!.Nombre);
        var bytes = r.Value.Contenido;
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes[3..]);
        var lineas = csv.Split("\r\n");
        Assert.Equal("Fecha,Envío,Evento,Chofer asignado,Usuario,Origen,Destino,Latitud,Longitud,Observaciones", lineas[0]);
        Assert.Contains("\"Dijo \"\"no\"\", y se fue\nsin firmar\"", csv);
        Assert.Contains("2026-11-06 22:30", csv); // hora de RD, no UTC
        Assert.Contains("Chofer rechazó la entrega", csv);
        Assert.Contains("Ramón Castillo", csv);
    }

    [Fact]
    public async Task Exportar_NeutralizaFormulasDeExcel()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        await EventoAsync(db, envio, TiposEventoCustodia.Rechazo, AhoraUtc.AddHours(-1), observaciones: "=HYPERLINK(\"x\")");

        var r = await Monitor(db, Transportacion()).ExportarAsync(new ConsultarEventosCustodiaRequest());

        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\"", Encoding.UTF8.GetString(r.Value!.Contenido));
    }

    [Fact]
    public async Task Exportar_MasDe50000_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        db.EventosCustodia.AddRange(Enumerable.Range(0, 50_001).Select(i => new EventoCustodia
        {
            EnvioId = envio.EnvioId, Tipo = TiposEventoCustodia.Escaneo, Fecha = AhoraUtc.AddSeconds(-i - 1)
        }));
        await db.SaveChangesAsync();

        var r = await Monitor(db, Transportacion()).ExportarAsync(new ConsultarEventosCustodiaRequest());

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal("Hay más de 50 000 eventos; reduce el rango de fechas.", r.Error);
    }

    [Fact]
    public async Task LineaDeTiempo_MezclaEstadosYEventosEnOrden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorChofer);
        var t0 = AhoraUtc.AddHours(-5);
        await EstadoAsync(e, envio, EstadoEnvioCodigos.EntregadoAChofer, t0);
        await EventoAsync(db, envio, TiposEventoCustodia.EntregaAChofer, t0);
        await EventoAsync(db, envio, TiposEventoCustodia.Escaneo, t0.AddMinutes(10));
        await EstadoAsync(e, envio, EstadoEnvioCodigos.RecibidoPorChofer, t0.AddMinutes(12));
        await EventoAsync(db, envio, TiposEventoCustodia.Confirmacion, t0.AddMinutes(12));

        var r = await Monitor(db, Transportacion()).ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(
            ["ESTADO:" + EstadoEnvioCodigos.EntregadoAChofer, "EVENTO:" + TiposEventoCustodia.EntregaAChofer,
             "EVENTO:" + TiposEventoCustodia.Escaneo, "ESTADO:" + EstadoEnvioCodigos.RecibidoPorChofer,
             "EVENTO:" + TiposEventoCustodia.Confirmacion],
            r.Value!.Select(x => $"{x.Clase}:{x.Codigo}"));
        Assert.Equal("Escaneó el QR", r.Value![2].Titulo);
    }

    [Fact]
    public async Task LineaDeTiempo_EnvioAntiguo_SoloEstados()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await EstadoAsync(e, envio, EstadoEnvioCodigos.EntregadoATransportacion, AhoraUtc.AddDays(-2));
        await EstadoAsync(e, envio, EstadoEnvioCodigos.EnTransito, AhoraUtc.AddDays(-1));

        var r = await Monitor(db, Transportacion()).ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.Equal(2, r.Value!.Count);
        Assert.All(r.Value, x => Assert.Equal("ESTADO", x.Clase));
    }

    [Fact]
    public async Task LineaDeTiempo_EnvioAjeno_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var ajeno = await EnvioDeOtraFilialAsync(e);

        var r = await Monitor(db, Filial()).ObtenerLineaDeTiempoAsync(ajeno.EnvioId);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    // --- Revisión de la fase 6 ---

    // El envío está en la bandeja de Transportación y aún no tiene Transporte: su detalle se abre,
    // así que su línea de tiempo también.
    [Fact]
    public async Task LineaDeTiempo_TransportacionEnvioEnSuBandejaSinTransporte_LaVe()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoATransportacion, conTransporte: false);
        await EstadoAsync(e, envio, EstadoEnvioCodigos.EntregadoATransportacion, AhoraUtc.AddHours(-1));

        var r = await Monitor(db, Transportacion()).ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Single(r.Value!);
    }

    // Un envío que ya llegó: Transportación audita su custodia, pero el resto de la historia
    // (que tampoco ve en el detalle) no es suyo.
    [Fact]
    public async Task LineaDeTiempo_TransportacionEnvioYaRecibido_SoloLosEventosDeCustodia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTecnologia);
        await EstadoAsync(e, envio, EstadoEnvioCodigos.RecibidoPorTecnologia, AhoraUtc.AddHours(-1));
        await EventoAsync(db, envio, TiposEventoCustodia.Confirmacion, AhoraUtc.AddHours(-3));

        var r = await Monitor(db, Transportacion()).ObtenerLineaDeTiempoAsync(envio.EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal("EVENTO", Assert.Single(r.Value!).Clase);
    }

    [Fact]
    public async Task LineaDeTiempo_EnvioInexistente_Forbidden_NoRevelaSiExiste()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Monitor(db, Filial()).ObtenerLineaDeTiempoAsync(987654);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    // La entrega del chofer en la sede que Transportación no confirma también es una alerta de custodia.
    [Fact]
    public async Task Indicadores_AlertasAbiertas_CuentaLaSedeSinConfirmar()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionTransportacion);
        db.Notificaciones.Add(AvisosDeCustodia.SedeSinConfirmar(envio, "Ramón Castillo", 30, AhoraUtc.AddMinutes(-5)));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Monitor(db, Transportacion()).ObtenerIndicadoresAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(1, r.Value!.AlertasAbiertas);
    }

    // "Alertas abiertas" son las de custodia; el aviso a Tecnología de "envío por retirar" no lo es.
    [Fact]
    public async Task Indicadores_AlertasAbiertas_SoloLasDeCustodia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion);
        db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTecnologia(envio, AhoraUtc.AddHours(-1)));
        await db.SaveChangesAsync();

        var r = await Monitor(db, FakeUserContext.Global(Guid.NewGuid())).ObtenerIndicadoresAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(0, r.Value!.AlertasAbiertas);
    }

    [Fact]
    public async Task Eventos_FechaFueraDeRango_Validacion_NoError500()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Monitor(db, Transportacion()).ConsultarEventosAsync(new ConsultarEventosCustodiaRequest
        {
            Desde = new DateTime(9999, 12, 30), Hasta = new DateTime(9999, 12, 31)
        });

        Assert.Equal(ErrorType.Validation, r.ErrorType);
    }

    [Fact]
    public async Task Eventos_92DiasSePermiten_93No()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);
        var monitor = Monitor(db, Transportacion());

        var de92 = await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest { Desde = HoyRd.AddDays(-91), Hasta = HoyRd });
        var de93 = await monitor.ConsultarEventosAsync(new ConsultarEventosCustodiaRequest { Desde = HoyRd.AddDays(-92), Hasta = HoyRd });

        Assert.True(de92.IsSuccess, de92.Error);
        Assert.Equal(ErrorType.Validation, de93.ErrorType);
    }

    // --- Ayudantes ---

    private static MonitorCustodiaService Monitor(SistemaEnviosDbContext db, IUserContext usuario)
    {
        var alcance = AlcanceDePrueba.Crear(db, usuario);
        return new MonitorCustodiaService(db, alcance, new NotificacionService(db, usuario, alcance),
            new RelojDePrueba(AhoraUtc));
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial", EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static async Task<Envio> EnvioDeOtraFilialAsync(EscenarioCustodia e)
    {
        var santiago = await e.Db.Ubicaciones.FirstOrDefaultAsync(x => x.CodigoCentro == "SANTIAGO");
        if (santiago is null)
        {
            santiago = new Ubicacion { Nombre = "Filial Santiago", CodigoCentro = "SANTIAGO", FilialExternaId = 42, Tipo = TipoUbicacionEnum.Filial, Activo = true };
            e.Db.Ubicaciones.Add(santiago);
            await e.Db.SaveChangesAsync();
        }
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EntregadoAChofer);
        envio.UbicacionOrigenId = santiago.UbicacionId;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static async Task EventoAsync(SistemaEnviosDbContext db, Envio envio, string tipo, DateTime fecha,
        Guid? usuario = default, ChoferInterno? chofer = null, string? observaciones = null)
    {
        db.EventosCustodia.Add(new EventoCustodia
        {
            EnvioId = envio.EnvioId,
            Tipo = tipo,
            Fecha = fecha,
            UsuarioId = usuario,
            ChoferInternoId = chofer?.ChoferInternoId,
            Observaciones = observaciones
        });
        await db.SaveChangesAsync();
    }

    private static async Task EstadoAsync(EscenarioCustodia e, Envio envio, string codigo, DateTime fecha)
    {
        e.Db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio
        {
            EnvioId = envio.EnvioId,
            EstadoEnvioId = e.Estados[codigo].EstadoEnvioId,
            Fecha = fecha,
            UbicacionId = envio.UbicacionOrigenId,
            UsuarioId = EscenarioCustodia.UsuarioFilial,
            FechaCreacion = fecha
        });
        await e.Db.SaveChangesAsync();
    }
}
