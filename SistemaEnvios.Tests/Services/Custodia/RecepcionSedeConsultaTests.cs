using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que Transportación ve antes de confirmar: los lotes que los choferes dicen haber dejado en
/// la sede (por token o por código corto) y, como respaldo, lo que sigue en tránsito hacia la sede.
/// </summary>
public sealed class RecepcionSedeConsultaTests
{
    private static readonly Guid UsuarioTransportacion = Guid.Parse("7a7a7a7a-0000-4000-8000-0000000000e1");
    private const string RolTransportacion = "Encargado Transportación";
    private const string RolTramite = "Tramite y Archivo";
    private static readonly DatosDispositivo Flota = new("10.1.2.3", "Android", 18.4861m, -69.9312m);
    private static readonly DateTime Inicio = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Pendientes_AgrupaPorLoteYChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var deRamon = new[] { await EnCaminoAsync(e, e.Chofer), await EnCaminoAsync(e, e.Chofer) };
        var deJose = await EnCaminoAsync(e, e.OtroChofer);
        // José entregó primero: su lote va antes (lo más viejo arriba).
        var loteJose = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferJose(), deJose);
        reloj.Avanzar(TimeSpan.FromMinutes(20));
        var loteRamon = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), deRamon);

        var r = await Servicio(db, reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var lotes = r.Value!.PorConfirmar;
        Assert.Equal(2, lotes.Count);
        // La bandeja no da el código de ningún chofer: lo muestra él. Solo dice que lo hay.
        Assert.All(lotes, x =>
        {
            Assert.Null(x.Token);
            Assert.Null(x.Codigo);
            Assert.True(x.TieneCodigo);
        });
        Assert.NotNull(loteJose.Token);
        Assert.Equal("José Encarnación", lotes[0].Chofer);
        Assert.Equal(Inicio, lotes[0].EntregadoEn);
        Assert.False(lotes[0].Vencido);
        Assert.Equal([deJose.EnvioId], lotes[0].Envios.Select(x => x.EnvioId));
        Assert.NotNull(loteRamon.Token);
        Assert.Equal("Ramón Castillo", lotes[1].Chofer);
        Assert.Equal(Inicio.AddMinutes(20), lotes[1].EntregadoEn);
        Assert.Equal(deRamon.Select(x => x.EnvioId).Order(), lotes[1].Envios.Select(x => x.EnvioId).Order());
        Assert.All(lotes.SelectMany(x => x.Envios), x => Assert.Equal("Filial La Vega", x.Filial));
        Assert.Empty(r.Value.EnTransito);
    }

    [Fact]
    public async Task Pendientes_IncluyeEnTransitoParaRespaldo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var enCamino = await EnCaminoAsync(e, e.Chofer, equipos: 2);
        // Sin chofer a cargo (transporte privado o sin asignación): no hay en nombre de quién recibir.
        await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, privado: true);
        var sinConfirmar = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito);
        await AlcancePerfilChoferTests.AsignarAsync(e, sinConfirmar, e.OtroChofer, activa: true);

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.PorConfirmar);
        var item = Assert.Single(r.Value.EnTransito);
        Assert.Equal(enCamino.EnvioId, item.EnvioId);
        Assert.Equal(enCamino.NumeroEnvio, item.NumeroEnvio);
        Assert.Equal("Filial La Vega", item.Filial);
        Assert.Equal("Ramón Castillo", item.Chofer);
        var equipos = await db.EnvioEquipos.Include(x => x.Equipo).Where(x => x.EnvioId == enCamino.EnvioId)
            .OrderBy(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(equipos.Select(x => x.EnvioEquipoId), item.Equipos.Select(x => x.EnvioEquipoId));
        Assert.All(item.Equipos, x => Assert.Equal("Laptop", x.TipoEquipo));
        Assert.Equal(equipos.Select(x => x.Equipo.NumeroSerie), item.Equipos.Select(x => x.Serial));
        Assert.Equal(equipos.Select(x => x.Equipo.CodigoActivo), item.Equipos.Select(x => x.Etiqueta));
    }

    [Fact]
    public async Task Pendientes_NoIncluyeHaciaFilial()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        await EnCaminoAsync(e, e.Chofer, DireccionEnvioEnum.HaciaFilial);
        var enFilial = await EnCaminoAsync(e, e.Chofer, DireccionEnvioEnum.HaciaFilial);
        Assert.True((await CambioDeChoferEnRutaTests.Choferes(db, CambioDeChoferEnRutaTests.ChoferRamon())
            .EntregarEnFilialAsync(new EntregaLoteRequest { EnvioIds = [enFilial.EnvioId] }, Flota)).IsSuccess);

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Empty(r.Value!.PorConfirmar);
        Assert.Empty(r.Value.EnTransito);
    }

    [Fact]
    public async Task Lote_PorToken_TraeEnviosYEquipos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await EnCaminoAsync(e, e.Chofer, equipos: 1), await EnCaminoAsync(e, e.Chofer, equipos: 3) };
        var otro = await EnCaminoAsync(e, e.OtroChofer);
        var lote = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), envios);
        await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferJose(), otro);

        var r = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(lote.Token, r.Value!.Token);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        Assert.Equal("Ramón Castillo", r.Value.Chofer);
        Assert.Equal(Inicio, r.Value.EntregadoEn);
        Assert.False(r.Value.Vencido);
        Assert.Equal(envios.Select(x => x.EnvioId), r.Value.Envios.Select(x => x.EnvioId));
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value.Envios.Select(x => x.NumeroEnvio));
        Assert.Equal([1, 3], r.Value.Envios.Select(x => x.Equipos.Count));
        Assert.All(r.Value.Envios, x => Assert.Equal(Inicio, x.EntregadoEn));
        Assert.All(r.Value.Envios, x => Assert.Equal("Filial La Vega", x.Filial));
        var equipos = await db.EnvioEquipos.Where(x => x.EnvioId == envios[1].EnvioId)
            .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
        Assert.Equal(equipos, r.Value.Envios[1].Equipos.Select(x => x.EnvioEquipoId));
    }

    [Fact]
    public async Task Lote_PorCodigo_MinusculasYEspacios()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), envio);

        var r = await Servicio(db).ObtenerLotePorCodigoAsync($"  {lote.Codigo.ToLowerInvariant()} ", Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(lote.Token, r.Value!.Token);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        Assert.Equal([envio.EnvioId], r.Value.Envios.Select(x => x.EnvioId));
    }

    // El teléfono del chofer lo muestra en dos grupos ("USJ 9EY") y así se escribe.
    [Theory]
    [InlineData(" ")]
    [InlineData("-")]
    [InlineData("  ")]
    public async Task Lote_PorCodigo_EnDosGruposComoLoMuestraElChofer(string separador)
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), envio);

        var r = await Servicio(db).ObtenerLotePorCodigoAsync($"{lote.Codigo[..3]}{separador}{lote.Codigo[3..].ToLowerInvariant()}", Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(lote.Token, r.Value!.Token);
    }

    [Fact]
    public async Task Lote_PorCodigo_Inexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        await EscenarioCustodia.CrearAsync(db);

        var r = await Servicio(db).ObtenerLotePorCodigoAsync("ZZZZZZ", Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("No hay una entrega pendiente con ese código.", r.Error);
    }

    [Fact]
    public async Task Lote_PorCodigo_DosLotesConElMismo_Conflict()
    {
        // El generador lo evita, pero si la base llegara a tenerlo no se adivina cuál era.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EnCaminoAsync(e, e.Chofer);
        var dos = await EnCaminoAsync(e, e.OtroChofer);
        await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), uno);
        var segundo = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferJose(), dos);
        foreach (var a in await db.AsignacionesChofer.Where(x => x.TokenEntregaSede == segundo.Token).ToListAsync())
            a.CodigoEntregaSede = (await db.AsignacionesChofer.FirstAsync(x => x.EnvioId == uno.EnvioId)).CodigoEntregaSede;
        await db.SaveChangesAsync();
        var codigo = (await db.AsignacionesChofer.FirstAsync(x => x.EnvioId == uno.EnvioId)).CodigoEntregaSede!;

        var r = await Servicio(db).ObtenerLotePorCodigoAsync(codigo, Flota);

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal("Ese código coincide con más de una entrega: recíbela desde la bandeja.", r.Error);
    }

    [Fact]
    public async Task Lote_CambioDelParametro_NoMueveElVencimientoGuardado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), envio);
        // Bajarlo a 30 min no acorta el código que el chofer ya tiene en el teléfono.
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoSede)).Valor = 30;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(90));

        var r = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.False(r.Value!.Vencido);
        Assert.Equal(Inicio.AddHours(2), (await db.AsignacionesChofer.AsNoTracking().SingleAsync(x => x.Activa)).VenceCodigoEntregaSede);
    }

    [Fact]
    public async Task Lote_FilaSinVencimientoGuardado_UsaElParametroVigente()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), envio);
        // Una entrega de antes de la columna: cuenta desde FechaCodigoEntregaSede con el valor de hoy.
        (await db.AsignacionesChofer.SingleAsync(x => x.Activa)).VenceCodigoEntregaSede = null;
        (await db.ParametrosSistema.SingleAsync(x => x.Codigo == ParametrosSistemaCodigos.MinVencimientoCodigoSede)).Valor = 60;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        reloj.Avanzar(TimeSpan.FromMinutes(60));

        var r = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota);

        Assert.True(r.Value!.Vencido);
    }

    [Fact]
    public async Task Lote_TokenVencido_MarcaVencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), envio);

        reloj.Avanzar(TimeSpan.FromHours(2).Subtract(TimeSpan.FromSeconds(1)));
        var vigente = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota);
        // Mismo borde que el chofer: a las 2 horas exactas ya no vale.
        reloj.Avanzar(TimeSpan.FromSeconds(1));
        var vencido = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota);
        var enBandeja = await Servicio(db, reloj).ObtenerPendientesAsync();

        Assert.True(vigente.IsSuccess, vigente.Error);
        Assert.False(vigente.Value!.Vencido);
        // Vencido igual se muestra: la pantalla dice que se reciba desde la bandeja.
        Assert.True(vencido.IsSuccess, vencido.Error);
        Assert.True(vencido.Value!.Vencido);
        Assert.Equal([envio.EnvioId], vencido.Value.Envios.Select(x => x.EnvioId));
        Assert.True(Assert.Single(enBandeja.Value!.PorConfirmar).Vencido);
    }

    [Fact]
    public async Task Lote_SinParametro_Vencen24Horas()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var lote = await EntregarAsync(db, reloj, CambioDeChoferEnRutaTests.ChoferRamon(), await EnCaminoAsync(e, e.Chofer));

        reloj.Avanzar(TimeSpan.FromHours(23));
        Assert.False((await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota)).Value!.Vencido);
        reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.True((await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Flota)).Value!.Vencido);
    }

    [Fact]
    public async Task Lote_TokenInexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), envio);

        var inexistente = await Servicio(db).ObtenerLotePorTokenAsync(Guid.NewGuid(), Flota);
        // Ya confirmado (la asignación se cerró): tampoco hay nada que mostrar.
        var asignacion = await db.AsignacionesChofer.SingleAsync();
        asignacion.Activa = false;
        asignacion.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        await db.SaveChangesAsync();
        var confirmado = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Flota);

        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
        Assert.Equal("No hay una entrega pendiente con ese QR.", inexistente.Error);
        Assert.Equal(ErrorType.NotFound, confirmado.ErrorType);
    }

    [Fact]
    public async Task Consultas_PerfilTramite_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), await EnCaminoAsync(e, e.Chofer));
        const string Mensaje = "Solo Transportación puede recibir lo que entrega el chofer en la sede.";

        foreach (var rol in new[] { RolTramite, "Administrador de Filial", "Chofer" })
        {
            var servicio = Servicio(db, rol: rol);
            var pendientes = await servicio.ObtenerPendientesAsync();
            var porToken = await servicio.ObtenerLotePorTokenAsync(lote.Token, Flota);
            var porCodigo = await servicio.ObtenerLotePorCodigoAsync(lote.Codigo, Flota);

            Assert.Equal(ErrorType.Forbidden, pendientes.ErrorType);
            Assert.Equal(Mensaje, pendientes.Error);
            Assert.Equal(ErrorType.Forbidden, porToken.ErrorType);
            Assert.Equal(Mensaje, porToken.Error);
            Assert.Equal(ErrorType.Forbidden, porCodigo.ErrorType);
            Assert.Equal(Mensaje, porCodigo.Error);
        }
    }

    [Fact]
    public async Task Consultas_Global_Permitido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), envio);
        var servicio = Servicio(db, rol: "Programador Senior");

        var pendientes = await servicio.ObtenerPendientesAsync();
        var porToken = await servicio.ObtenerLotePorTokenAsync(lote.Token, Flota);
        var porCodigo = await servicio.ObtenerLotePorCodigoAsync(lote.Codigo, Flota);

        Assert.True(pendientes.IsSuccess, pendientes.Error);
        // Ni Global obtiene el código desde la bandeja; por token o por código, quien ya lo tiene, sí.
        Assert.Null(Assert.Single(pendientes.Value!.PorConfirmar).Token);
        Assert.True(porToken.IsSuccess, porToken.Error);
        Assert.True(porCodigo.IsSuccess, porCodigo.Error);
        Assert.Equal(lote.Codigo, porToken.Value!.Codigo);
    }

    /// <summary>Transportación no obtiene de la bandeja el código del chofer: lo muestra el chofer.</summary>
    [Fact]
    public async Task Pendientes_Transportacion_NoObtieneElCodigoDelChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EnCaminoAsync(e, e.Chofer);
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), envio);

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var enBandeja = Assert.Single(r.Value!.PorConfirmar);
        Assert.Null(enBandeja.Token);
        Assert.Null(enBandeja.Codigo);
        Assert.True(enBandeja.TieneCodigo);
        var json = System.Text.Json.JsonSerializer.Serialize(r.Value);
        Assert.DoesNotContain(lote.Token.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(lote.Codigo, json);
    }

    /// <summary>
    /// Lo que ya quedó como faltante en un tramo anterior no lo tiene nadie: no se lista para
    /// verificar (la misma regla que el chofer al confirmar).
    /// </summary>
    [Fact]
    public async Task Pendientes_NoListaEquiposYaFaltantes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var porConfirmar = await EnCaminoAsync(e, e.Chofer, equipos: 3);
        var enRuta = await EnCaminoAsync(e, e.OtroChofer, equipos: 2);
        foreach (var envio in new[] { porConfirmar, enRuta })
        {
            var primero = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).MinAsync(x => x.EnvioEquipoId);
            db.Incidencias.Add(new Incidencia
            {
                EnvioId = envio.EnvioId, EnvioEquipoId = primero, Tipo = TiposIncidencia.Faltante,
                Descripcion = "Faltante detectado en el cambio de chofer.", FechaCreacion = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        var lote = await EntregarAsync(db, TimeProvider.System, CambioDeChoferEnRutaTests.ChoferRamon(), porConfirmar);

        var pendientes = await Servicio(db).ObtenerPendientesAsync();
        var porToken = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Flota);

        Assert.True(pendientes.IsSuccess, pendientes.Error);
        Assert.Equal(2, Assert.Single(Assert.Single(pendientes.Value!.PorConfirmar).Envios).Equipos.Count);
        Assert.Single(Assert.Single(pendientes.Value.EnTransito).Equipos);
        Assert.Equal(2, Assert.Single(porToken.Value!.Envios).Equipos.Count);
    }

    /// <summary>Envío en tránsito con la asignación de <paramref name="chofer"/> ya confirmada.</summary>
    private static async Task<Envio> EnCaminoAsync(
        EscenarioCustodia e, ChoferInterno chofer, DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaTecnologia, int equipos = 2)
    {
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransito, direccion, equipos, chofer: chofer);
        var a = await AlcancePerfilChoferTests.AsignarAsync(e, envio, chofer, activa: true);
        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        a.FechaConfirmacion = DateTime.UtcNow;
        await e.Db.SaveChangesAsync();
        return envio;
    }

    private static async Task<EntregaSedeResponse> EntregarAsync(
        SistemaEnviosDbContext db, TimeProvider reloj, IUserContext chofer, params Envio[] envios)
    {
        var r = await new ChoferService(db, new UnitOfWork(db), chofer, new MaquinaEstados(db), new RegistroCustodia(db), reloj,
                new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator())
            .EntregarEnTransportacionAsync(new EntregaLoteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Flota);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private static async Task ParametroMinutosAsync(SistemaEnviosDbContext db, int minutos)
    {
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.MinVencimientoCodigoSede, Valor = minutos, Unidad = "minutos",
            Minimo = 5, Maximo = 10080, Descripcion = "Minutos que sirve el código."
        });
        await db.SaveChangesAsync();
    }

    private static RecepcionSedeService Servicio(SistemaEnviosDbContext db, TimeProvider? reloj = null, string rol = RolTransportacion)
    {
        if (!db.PerfilesPorPosicion.Any(x => x.Posicion == RolTramite))
        {
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = RolTramite, Perfil = (byte)PerfilAlcance.TramiteArchivo });
            db.SaveChanges();
        }
        var contexto = new FakeUserContextConNombre(UsuarioTransportacion, "Carmen Rosario", [rol]);
        return RecepcionSedeConfirmarTests.Servicio(db, reloj, contexto);
    }
}
