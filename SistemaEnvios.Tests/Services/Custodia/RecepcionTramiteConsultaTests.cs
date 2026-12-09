using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Tramite;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que soporte técnico ve antes de confirmar lo que entrega Trámite y Archivo: los lotes que
/// Trámite dice haber dejado (por token o por código corto) y, para recibir sin el código, solo lo
/// que quedó sin traslado activo (huérfano).
/// </summary>
public sealed class RecepcionTramiteConsultaTests
{
    internal static readonly Guid UsuarioSoporte = Guid.Parse("7ec07ec0-0000-4000-8000-0000000000e2");
    internal const string RolTecnologia = "Soporte Técnico";
    internal const string RolTramite = "Tramite y Archivo";
    internal const string Ana = "Ana Mercedes Peña";
    internal const string Luis = "Luis Almonte";
    private static readonly DatosDispositivo Telefono = new("10.1.2.9", "iPhone", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Pendientes_AgrupaPorToken()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var deAna = new[] { await e.EnvioEnTransportacionAsync(2), await e.EnvioEnTransportacionAsync(1) };
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), deAna);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        // Luis entregó primero: su lote va antes (lo más viejo arriba).
        var loteLuis = await EntregarAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis, reloj), deLuis);
        reloj.Avanzar(TimeSpan.FromMinutes(20));
        var loteAna = await EntregarAsync(db, Tramite(db, reloj: reloj), deAna);

        var r = await Servicio(db, reloj).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var lotes = r.Value!.PorConfirmar;
        Assert.Equal(2, lotes.Count);
        // La bandeja no da el código de nadie: lo muestra Trámite. Solo dice que lo hay.
        Assert.All(lotes, x =>
        {
            Assert.Null(x.Token);
            Assert.Null(x.Codigo);
            Assert.True(x.TieneCodigo);
        });
        Assert.NotNull(loteLuis.Token);
        Assert.Equal(Luis, lotes[0].EntregadoPor);
        Assert.Equal(Inicio, lotes[0].EntregadoEn);
        Assert.False(lotes[0].Vencido);
        Assert.Equal([deLuis.EnvioId], lotes[0].Envios.Select(x => x.EnvioId));
        Assert.NotNull(loteAna.Token);
        Assert.Equal(Ana, lotes[1].EntregadoPor);
        Assert.Equal(Inicio.AddMinutes(20), lotes[1].EntregadoEn);
        Assert.Equal(deAna.Select(x => x.EnvioId).Order(), lotes[1].Envios.Select(x => x.EnvioId).Order());
        Assert.All(lotes.SelectMany(x => x.Envios), x => Assert.Equal("Filial La Vega", x.Filial));
        Assert.All(lotes[1].Envios, x =>
        {
            Assert.Equal(Ana, x.EntregadoPor);
            Assert.Equal(Inicio.AddMinutes(20), x.EntregadoEn);
            Assert.Equal(0, x.EquiposFaltantes);
        });
        Assert.Empty(r.Value.SinDeclarar);
    }

    [Fact]
    public async Task Pendientes_EnNombreDe_DiceQuienEntrego()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var deLuis = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), deLuis);
        var entrega = await Tramite(db).EntregarEnNombreAsync(
            new EntregarEnNombreRequest { EnvioId = deLuis.EnvioId, Motivo = "Luis salió" }, Telefono);
        Assert.True(entrega.IsSuccess, entrega.Error);
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        // Quien está frente a soporte es Ana, no Luis (el dueño del traslado).
        var lote = Assert.Single(r.Value!.PorConfirmar);
        Assert.Equal(Ana, lote.EntregadoPor);
        Assert.Equal(Ana, Assert.Single(lote.Envios).EntregadoPor);
    }

    /// <summary>
    /// "Sin declarar" (lo que se recibe sin código) solo trae los huérfanos: envíos de Trámite sin
    /// traslado activo. Lo que Trámite trajo sin marcar la entrega no sale: lo sigue teniendo
    /// Trámite, y no se recibe hasta que pulse "Entregué" y muestre su código.
    /// </summary>
    [Fact]
    public async Task Pendientes_SinDeclarar_SoloHuerfanos()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var encima = await e.EnvioEnTransportacionAsync(2);
        var entregado = await e.EnvioEnTransportacionAsync(1);
        // Todavía en Transportación: nadie de Trámite lo lleva, no es de esta pantalla.
        await e.EnvioEnTransportacionAsync(1);
        // En un paso de Trámite sin traslado (dato viejo o movido a mano).
        var huerfano = await e.EnvioAsync(EstadoEnvioCodigos.RecibidoPorTramiteArchivo);
        await RecogerAsync(db, Tramite(db, EscenarioCustodia.UsuarioOtroTramite, Luis), encima);
        await RecogerAsync(db, Tramite(db), entregado);
        await EntregarAsync(db, Tramite(db), entregado);

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(entregado.EnvioId, Assert.Single(Assert.Single(r.Value!.PorConfirmar).Envios).EnvioId);
        var sin = Assert.Single(r.Value.SinDeclarar);
        Assert.Equal(huerfano.EnvioId, sin.EnvioId);
        Assert.Equal(huerfano.NumeroEnvio, sin.NumeroEnvio);
        // Sin traslado no se sabe quién: se dice Trámite y Archivo.
        Assert.Equal("Trámite y Archivo", sin.EntregadoPor);
        Assert.Null(sin.EntregadoEn);
        Assert.DoesNotContain(r.Value.SinDeclarar, x => x.EnvioId == encima.EnvioId);
    }

    [Fact]
    public async Task Pendientes_SinTokenUnLotePorEnvio()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(1) };
        await RecogerAsync(db, Tramite(db), envios);
        await EntregarAsync(db, Tramite(db), envios);
        // Como los entregados antes del despliegue: en ENTREGADO_TECNOLOGIA, sin token ni código.
        foreach (var anterior in await db.TrasladosTramite.ToListAsync())
        {
            anterior.TokenEntrega = null;
            anterior.CodigoEntrega = null;
            anterior.FechaCodigoEntrega = null;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.PorConfirmar.Count);
        Assert.All(r.Value.PorConfirmar, x =>
        {
            Assert.Null(x.Token);
            Assert.Null(x.Codigo);
            // Sin QR ni código que valgan: solo se recibe desde la PC con motivo.
            Assert.True(x.Vencido);
            Assert.Equal(Ana, x.EntregadoPor);
            Assert.Single(x.Envios);
        });
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), r.Value.PorConfirmar.Select(x => x.Envios[0].EnvioId).Order());
    }

    [Fact]
    public async Task Lote_PorToken_TraeEnviosYEquiposSinLosFaltantes()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await e.EnvioEnTransportacionAsync(1), await e.EnvioEnTransportacionAsync(3) };
        var otro = await e.EnvioEnTransportacionAsync(1);
        // Uno de los tres ya quedó como faltante en un tramo anterior: no lo tiene nadie.
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envios[1].EnvioId)
            .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
        await IncidenciaAsync(db, envios[1], lineas[0], TiposIncidencia.Faltante, "Falta al recibir en Transportación del chofer Ramón: no venía.");
        await RecogerAsync(db, Tramite(db), [.. envios, otro]);
        var lote = await EntregarAsync(db, Tramite(db, reloj: reloj), envios);
        await EntregarAsync(db, Tramite(db, reloj: reloj), otro);

        var r = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(lote.Token, r.Value!.Token);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        Assert.Equal(Ana, r.Value.EntregadoPor);
        Assert.Equal(Inicio, r.Value.EntregadoEn);
        Assert.False(r.Value.Vencido);
        Assert.Equal(envios.Select(x => x.EnvioId), r.Value.Envios.Select(x => x.EnvioId));
        Assert.Equal(envios.Select(x => x.NumeroEnvio), r.Value.Envios.Select(x => x.NumeroEnvio));
        Assert.Equal([1, 2], r.Value.Envios.Select(x => x.Equipos.Count));
        Assert.Equal([0, 1], r.Value.Envios.Select(x => x.EquiposFaltantes));
        Assert.Equal(lineas[1..], r.Value.Envios[1].Equipos.Select(x => x.EnvioEquipoId));
        var equipo = await db.EnvioEquipos.Include(x => x.Equipo).SingleAsync(x => x.EnvioEquipoId == lineas[1]);
        var respuesta = r.Value.Envios[1].Equipos[0];
        Assert.Equal("Laptop", respuesta.TipoEquipo);
        Assert.Equal(equipo.Equipo.NumeroSerie, respuesta.Serial);
        Assert.Equal(equipo.Equipo.CodigoActivo, respuesta.Etiqueta);
        Assert.Null(respuesta.ProblemaConocido);
    }

    /// <summary>
    /// Una recepción abierta de antes (a medio verificar): lo ya verificado no se vuelve a pedir.
    /// </summary>
    [Fact]
    public async Task Lote_RecepcionAbiertaPrevia_NoPideLoYaVerificado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId)
            .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
        db.Recepciones.Add(new Recepcion
        {
            EnvioId = envio.EnvioId, EstadoRecepcion = EstadoRecepcionEnum.EnProceso, UsuarioQueAsignoId = UsuarioSoporte,
            Equipos =
            [
                new RecepcionEquipo { EnvioEquipoId = lineas[0], EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Verificado, FechaVerificacion = Inicio },
                new RecepcionEquipo { EnvioEquipoId = lineas[1], EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.Pendiente }
            ]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal([lineas[1]], Assert.Single(r.Value!.Envios).Equipos.Select(x => x.EnvioEquipoId));
    }

    [Fact]
    public async Task Lote_PorCodigo_MinusculasYEspacios()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).ObtenerLotePorCodigoAsync($"  {lote.Codigo.ToLowerInvariant()} ", Telefono);
        var enDosGrupos = await Servicio(db).ObtenerLotePorCodigoAsync($"{lote.Codigo[..3]} {lote.Codigo[3..].ToLowerInvariant()}", Telefono);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(lote.Token, r.Value!.Token);
        Assert.Equal(lote.Codigo, r.Value.Codigo);
        Assert.Equal([envio.EnvioId], r.Value.Envios.Select(x => x.EnvioId));
        Assert.True(enDosGrupos.IsSuccess, enDosGrupos.Error);
        Assert.Equal(lote.Token, enDosGrupos.Value!.Token);
    }

    [Fact]
    public async Task Lote_PorCodigo_TrasladoCerrado_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        // Solo los traslados activos: uno cerrado no sigue por confirmar aunque guarde el código.
        (await db.TrasladosTramite.SingleAsync()).Activo = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var r = await Servicio(db).ObtenerLotePorCodigoAsync(lote.Codigo, Telefono);
        var inexistente = await Servicio(db).ObtenerLotePorCodigoAsync("ZZZZZZ", Telefono);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Equal("No hay ninguna entrega por confirmar con ese código.", r.Error);
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
        Assert.Equal("No hay ninguna entrega por confirmar con ese código.", inexistente.Error);
    }

    [Fact]
    public async Task Lote_TokenVencido_MarcaVencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        await ParametroMinutosAsync(db, 2 * 60);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db, reloj: reloj), envio);

        reloj.Avanzar(TimeSpan.FromHours(2).Subtract(TimeSpan.FromSeconds(1)));
        var vigente = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Telefono);
        // Mismo borde que la sede: a las 2 horas exactas ya no vale.
        reloj.Avanzar(TimeSpan.FromSeconds(1));
        var vencido = await Servicio(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Telefono);
        var porCodigo = await Servicio(db, reloj).ObtenerLotePorCodigoAsync(lote.Codigo, Telefono);
        var enBandeja = await Servicio(db, reloj).ObtenerPendientesAsync();

        Assert.True(vigente.IsSuccess, vigente.Error);
        Assert.False(vigente.Value!.Vencido);
        // Vencido igual se muestra: la pantalla dice que Trámite lo renueve o que se reciba desde la PC.
        Assert.True(vencido.IsSuccess, vencido.Error);
        Assert.True(vencido.Value!.Vencido);
        Assert.Equal([envio.EnvioId], vencido.Value.Envios.Select(x => x.EnvioId));
        Assert.True(porCodigo.Value!.Vencido);
        Assert.True(Assert.Single(enBandeja.Value!.PorConfirmar).Vencido);
    }

    [Fact]
    public async Task Lote_TokenInexistente_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var inexistente = await Servicio(db).ObtenerLotePorTokenAsync(Guid.NewGuid(), Telefono);
        // Ya recibido (el envío salió de ENTREGADO_TECNOLOGIA): tampoco hay nada que mostrar.
        var recibido = await db.Envios.SingleAsync(x => x.EnvioId == envio.EnvioId);
        recibido.EstadoEnvioId = e.Estados[EstadoEnvioCodigos.RecibidoPorTecnologia].EstadoEnvioId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var confirmado = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Telefono);

        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
        Assert.Equal("No hay ninguna entrega por confirmar con ese código.", inexistente.Error);
        Assert.Equal(ErrorType.NotFound, confirmado.ErrorType);
    }

    [Fact]
    public async Task Lote_EquipoDanadoPrevio_TraeProblemaConocido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(3);
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId)
            .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
        await IncidenciaAsync(db, envio, lineas[0], TiposIncidencia.Dano, "Dañado al recibir en Transportación: pantalla rota.", Inicio);
        // Del mismo equipo, la más reciente es la que se muestra.
        await IncidenciaAsync(db, envio, lineas[0], TiposIncidencia.Dano, "Dañado al recoger: pantalla rota y bisagra floja.", Inicio.AddHours(1));
        await IncidenciaAsync(db, envio, lineas[1], TiposIncidencia.Incompleto, "Incompleto: sin cargador.", Inicio);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        var equipos = Assert.Single(r.Value!.Envios).Equipos;
        Assert.Equal(lineas, equipos.Select(x => x.EnvioEquipoId));
        Assert.Equal("Dañado al recoger: pantalla rota y bisagra floja.", equipos[0].ProblemaConocido);
        Assert.Equal("Incompleto: sin cargador.", equipos[1].ProblemaConocido);
        Assert.Null(equipos[2].ProblemaConocido);
        Assert.Equal(TiposIncidencia.Dano, equipos[0].ProblemaConocidoTipo);
        Assert.Equal(TiposIncidencia.Incompleto, equipos[1].ProblemaConocidoTipo);
        Assert.Null(equipos[2].ProblemaConocidoTipo);
    }

    /// <summary>
    /// Una incidencia registrada a mano trae texto libre: el tipo sale de la incidencia, no de cómo
    /// empieza la descripción. Y si tras un DANO la más reciente es INCOMPLETO, manda la más reciente.
    /// </summary>
    [Fact]
    public async Task Lote_IncidenciaManualTextoLibre_TraeElTipoDeLaIncidencia()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(2);
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId)
            .OrderBy(x => x.EnvioEquipoId).Select(x => x.EnvioEquipoId).ToListAsync();
        await IncidenciaAsync(db, envio, lineas[0], TiposIncidencia.Incompleto, "Le falta el cargador", Inicio);
        await IncidenciaAsync(db, envio, lineas[1], TiposIncidencia.Dano, "Pantalla rota", Inicio);
        await IncidenciaAsync(db, envio, lineas[1], TiposIncidencia.Incompleto, "Sin la base del monitor", Inicio.AddHours(1));
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).ObtenerLotePorTokenAsync(lote.Token, Telefono);

        Assert.True(r.IsSuccess, r.Error);
        var equipos = Assert.Single(r.Value!.Envios).Equipos;
        Assert.Equal("Le falta el cargador", equipos[0].ProblemaConocido);
        Assert.Equal(TiposIncidencia.Incompleto, equipos[0].ProblemaConocidoTipo);
        Assert.Equal("Sin la base del monitor", equipos[1].ProblemaConocido);
        Assert.Equal(TiposIncidencia.Incompleto, equipos[1].ProblemaConocidoTipo);
    }

    [Fact]
    public async Task Consultas_PerfilTramite_Forbidden()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        const string Mensaje = "Solo Tecnología puede recibir lo que entrega Trámite y Archivo.";

        foreach (var rol in new[] { RolTramite, "Encargado Transportación", "Administrador de Filial", "Chofer" })
        {
            var servicio = Servicio(db, rol: rol);
            var pendientes = await servicio.ObtenerPendientesAsync();
            var porToken = await servicio.ObtenerLotePorTokenAsync(lote.Token, Telefono);
            var porCodigo = await servicio.ObtenerLotePorCodigoAsync(lote.Codigo, Telefono);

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
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);
        var servicio = Servicio(db, rol: "Programador Senior");

        var pendientes = await servicio.ObtenerPendientesAsync();
        var porToken = await servicio.ObtenerLotePorTokenAsync(lote.Token, Telefono);
        var porCodigo = await servicio.ObtenerLotePorCodigoAsync(lote.Codigo, Telefono);

        Assert.True(pendientes.IsSuccess, pendientes.Error);
        // Ni Global obtiene el código desde la bandeja; por token o por código, quien ya lo tiene, sí.
        Assert.Null(Assert.Single(pendientes.Value!.PorConfirmar).Token);
        Assert.True(porToken.IsSuccess, porToken.Error);
        Assert.True(porCodigo.IsSuccess, porCodigo.Error);
        Assert.Equal(lote.Codigo, porToken.Value!.Codigo);
        Assert.Equal(lote.Token, porCodigo.Value!.Token);
    }

    /// <summary>
    /// Soporte no puede sacar el código de una entrega de la bandeja: si pudiera, confirmaría sin
    /// que Trámite se lo mostrara. Ni el token ni el código aparecen en ninguna parte de la respuesta.
    /// </summary>
    [Fact]
    public async Task Pendientes_Tecnologia_NoObtieneElCodigoDeNingunLote()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioEnTransportacionAsync(1);
        await RecogerAsync(db, Tramite(db), envio);
        var lote = await EntregarAsync(db, Tramite(db), envio);

        var r = await Servicio(db).ObtenerPendientesAsync();

        Assert.True(r.IsSuccess, r.Error);
        var enBandeja = Assert.Single(r.Value!.PorConfirmar);
        Assert.Null(enBandeja.Token);
        Assert.Null(enBandeja.Codigo);
        Assert.True(enBandeja.TieneCodigo);
        Assert.False(enBandeja.Vencido);
        var json = System.Text.Json.JsonSerializer.Serialize(r.Value);
        Assert.DoesNotContain(lote.Token.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(lote.Codigo, json);
    }

    internal static async Task IncidenciaAsync(
        SistemaEnviosDbContext db, Envio envio, int envioEquipoId, string tipo, string descripcion, DateTime? fecha = null)
    {
        db.Incidencias.Add(new Incidencia
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = envioEquipoId, Tipo = tipo,
            Descripcion = descripcion, FechaCreacion = fecha ?? DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    internal static async Task ParametroMinutosAsync(SistemaEnviosDbContext db, int minutos)
    {
        db.ParametrosSistema.Add(new ParametroSistema
        {
            Codigo = ParametrosSistemaCodigos.MinVencimientoCodigoTecnologia, Valor = minutos, Unidad = "minutos",
            Minimo = 5, Maximo = 10080, Descripcion = "Minutos que sirve el código."
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    /// <summary>Trámite recoge todo conforme (los ya faltantes no se le piden).</summary>
    internal static async Task RecogerAsync(SistemaEnviosDbContext db, TramiteService servicio, params Envio[] envios)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var envio in envios)
        {
            var equipos = await db.EnvioEquipos
                .Where(x => x.EnvioId == envio.EnvioId
                    && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
                .Select(x => x.EnvioEquipoId).ToListAsync();
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos = [.. equipos.Select(x => new EquipoRecogidoRequest { EnvioEquipoId = x, Resultado = ResultadoRecogidaEquipoEnum.Recibido })]
            });
        }
        var r = await servicio.RecogerAsync(new RecogerRequest { Envios = lista }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
    }

    internal static async Task<EntregaTramiteResponse> EntregarAsync(SistemaEnviosDbContext db, TramiteService servicio, params Envio[] envios)
    {
        var r = await servicio.EntregarAsync(new EntregarTramiteRequest { EnvioIds = [.. envios.Select(x => x.EnvioId)] }, Telefono);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        return r.Value!;
    }

    internal static TramiteService Tramite(SistemaEnviosDbContext db, Guid? usuario = null, string nombre = Ana, TimeProvider? reloj = null)
    {
        Perfiles(db);
        var contexto = new FakeUserContextConNombre(usuario ?? EscenarioCustodia.UsuarioTramite, nombre, [RolTramite]);
        return new TramiteService(db, new UnitOfWork(db), contexto, AlcanceDePrueba.Crear(db, contexto),
            new MaquinaEstados(db), new RegistroCustodia(db), reloj ?? TimeProvider.System, new RecogerRequestValidator(),
            new EntregarTramiteRequestValidator(), new EntregarEnNombreRequestValidator(), SemaforoDePrueba.Crear(db));
    }

    internal static RecepcionTramiteService Servicio(SistemaEnviosDbContext db, TimeProvider? reloj = null, string rol = RolTecnologia)
    {
        Perfiles(db);
        var contexto = new FakeUserContextConNombre(UsuarioSoporte, "Pedro Soporte", [rol]);
        return RecepcionTramiteConfirmarTests.Servicio(db, reloj, contexto);
    }

    internal static void Perfiles(SistemaEnviosDbContext db)
    {
        foreach (var (posicion, perfil) in new[] { (RolTramite, PerfilAlcance.TramiteArchivo), (RolTecnologia, PerfilAlcance.Tecnologia) })
        {
            if (db.PerfilesPorPosicion.Any(x => x.Posicion == posicion)) continue;
            db.PerfilesPorPosicion.Add(new PerfilPosicion { Posicion = posicion, Perfil = (byte)perfil });
            db.SaveChanges();
        }
    }
}
