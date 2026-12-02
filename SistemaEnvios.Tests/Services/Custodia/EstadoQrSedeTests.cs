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

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Lo que ve el chofer mientras muestra el QR de la entrega en la sede (estado del sondeo y "Mis
/// envíos"), generar otro código cuando está tomado y el liberar del superadministrador.
/// </summary>
public sealed class EstadoQrSedeTests
{
    private static readonly DatosDispositivo Celular = new("10.9.9.9", "Chrome Android", null, null);
    private static readonly DatosDispositivo Oficina = new("10.0.0.7", "Firefox", null, null);
    private static readonly DateTime Inicio = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------ Estado

    [Fact]
    public async Task Estado_SinToma_Esperando()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envios);

        var r = await Chofer(db).EstadoEntregaSedeAsync([.. envios.Select(x => x.EnvioId)]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), r.Value);
    }

    [Fact]
    public async Task Estado_Tomado_EscaneadoConNombreYHora()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await TomaQrSedeTests.EntregarAsync(db, reloj, envios);
        reloj.Avanzar(TimeSpan.FromMinutes(4));
        Assert.True((await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Chofer(db, reloj).EstadoEntregaSedeAsync([envios[0].EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Escaneado, "Carmen Rosario", Inicio.AddMinutes(4), null, null), r.Value);
    }

    [Fact]
    public async Task Estado_Vencido_Vencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        await TomaQrSedeTests.EntregarAsync(db, reloj, envio);
        reloj.Avanzar(TimeSpan.FromHours(24));

        var r = await Chofer(db, reloj).EstadoEntregaSedeAsync([envio.EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEntregaQrEnum.Vencido, r.Value!.Estado);
    }

    [Fact]
    public async Task Estado_Confirmado_ConfirmadoPorYFecha()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await TomaQrSedeTests.EntregarAsync(db, reloj, envios);
        Assert.True((await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(7));
        var recibido = await TomaQrSedeTests.Carmen(db, reloj).RecibirAsync(
            await RecepcionSedeConfirmarTests.TodoRecibidoAsync(db, ViaRecepcionSedeEnum.Qr, envios, token: lote.Token), Celular);
        Assert.True(recibido.IsSuccess, recibido.Error);
        db.ChangeTracker.Clear();

        var r = await Chofer(db, reloj).EstadoEntregaSedeAsync([.. envios.Select(x => x.EnvioId)]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Confirmado, null, null, "Carmen Rosario", Inicio.AddMinutes(7)), r.Value);
    }

    [Fact]
    public async Task Estado_EnviosDeOtroChofer_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envio);

        var deJose = await Chofer(db, usuario: CambioDeChoferEnRutaTests.ChoferJose()).EstadoEntregaSedeAsync([envio.EnvioId]);
        var inexistente = await Chofer(db).EstadoEntregaSedeAsync([envio.EnvioId, 987654]);

        Assert.Equal(ErrorType.NotFound, deJose.ErrorType);
        Assert.DoesNotContain(envio.NumeroEnvio, deJose.Error);
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
    }

    [Fact]
    public async Task MisEnvios_LoteTomado_SinCodigoConEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await TomaQrSedeTests.EntregarAsync(db, reloj, envio);
        Assert.Equal(lote.Codigo, (await Item(db, reloj)).CodigoEntregaSede);
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.True((await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var item = await Item(db, reloj);

        // El token se conserva (es la clave del lote y la ruta de renovar); el código no se da.
        Assert.Equal(lote.Token, item.TokenEntregaSede);
        Assert.Null(item.CodigoEntregaSede);
        Assert.Equal("Carmen Rosario", item.EscaneadoSedePor);
        Assert.Equal(Inicio.AddMinutes(1), item.FechaEscaneoSede);
    }

    // ------------------------------------------------------------------ Renovar con liberar

    [Fact]
    public async Task Renovar_Tomado_SinLiberar_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envio);
        Assert.True((await TomaQrSedeTests.Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        // "Mostrar código" justo cuando Transportación escanea: no suelta la toma.
        var r = await Chofer(db).RenovarEntregaSedeAsync(lote.Token, liberar: false);

        Assert.Equal((ErrorType.Conflict, "Ya lo está recibiendo Carmen Rosario."), (r.ErrorType, r.Error));
        db.ChangeTracker.Clear();
        var fila = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(lote.Token, fila.TokenEntregaSede);
        Assert.Equal(RecepcionSedeConfirmarTests.UsuarioTransportacion, fila.EscaneoSedePorUsuarioId);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
    }

    [Fact]
    public async Task Renovar_Tomado_Liberar_CodigoNuevoYTomaBorrada()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await TomaQrSedeTests.EntregarAsync(db, reloj, envios);
        Assert.True((await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
        reloj.Avanzar(TimeSpan.FromMinutes(10));

        // Aunque el código anterior siga vigente.
        var r = await Chofer(db, reloj).RenovarEntregaSedeAsync(lote.Token, liberar: true);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Token, r.Value!.Token);
        Assert.NotEqual(lote.Codigo, r.Value.Codigo);
        db.ChangeTracker.Clear();
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x =>
        {
            Assert.Equal(r.Value.Token, x.TokenEntregaSede);
            Assert.Equal(r.Value.Codigo, x.CodigoEntregaSede);
            Assert.Null(x.EscaneoSedePorUsuarioId);
            Assert.Null(x.NombreEscaneoSede);
            Assert.Null(x.FechaEscaneoSede);
        });
        var liberados = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), liberados.Select(x => x.EnvioId).Order());
        Assert.All(liberados, x =>
        {
            Assert.Equal("Ramón Castillo generó otro código; Carmen Rosario ya no puede confirmar.", x.Observaciones);
            Assert.Equal(EscenarioCustodia.UsuarioChofer, x.UsuarioId);
            Assert.Equal(reloj.Ahora, x.Fecha);
        });
        // El token viejo ya no abre el lote; el nuevo lo puede tomar otro.
        Assert.Equal(ErrorType.NotFound, (await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(lote.Token, Celular)).ErrorType);
        var luis = await TomaQrSedeTests.Luis(db, reloj).ObtenerLotePorTokenAsync(r.Value.Token, Celular);
        Assert.True(luis.IsSuccess, luis.Error);
        Assert.Equal("Luis Peña", luis.Value!.EscaneadoPor);
    }

    [Fact]
    public async Task Renovar_SinTomaVigente_MismoCodigo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var lote = await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envio);

        var sinLiberar = await Chofer(db).RenovarEntregaSedeAsync(lote.Token, liberar: false);
        var conLiberar = await Chofer(db).RenovarEntregaSedeAsync(lote.Token, liberar: true);

        Assert.Equal((lote.Token, lote.Codigo), (sinLiberar.Value!.Token, sinLiberar.Value.Codigo));
        Assert.Equal((lote.Token, lote.Codigo), (conLiberar.Value!.Token, conLiberar.Value.Codigo));
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
    }

    // ------------------------------------------------------------------ La toma termina con la vigencia

    [Fact]
    public async Task Estado_TomadoYVencido_Vencido()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var lote = await TomadoAsync(db, e, reloj);
        reloj.Avanzar(TimeSpan.FromHours(24));

        var r = await Chofer(db, reloj).EstadoEntregaSedeAsync([lote.EnvioId]);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Vencido, null, null, null, null), r.Value);
    }

    [Fact]
    public async Task MisEnvios_TomadoYVencido_SinEscaneadoPor()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var lote = await TomadoAsync(db, e, reloj);
        reloj.Avanzar(TimeSpan.FromHours(24));

        var item = await Item(db, reloj);

        // Un lote vencido como cualquier otro: con su código (vencido) y sin quién lo tomó.
        Assert.Equal(lote.Entrega.Token, item.TokenEntregaSede);
        Assert.Equal(lote.Entrega.Codigo, item.CodigoEntregaSede);
        Assert.True(item.VenceEntregaSede <= reloj.Ahora);
        Assert.Null(item.EscaneadoSedePor);
        Assert.Null(item.FechaEscaneoSede);
    }

    [Fact]
    public async Task Renovar_TomadoYVencido_SinLiberar_GeneraNuevo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var lote = await TomadoAsync(db, e, reloj);
        reloj.Avanzar(TimeSpan.FromHours(24));

        // "Generar código nuevo" de siempre, sin liberar.
        var r = await Chofer(db, reloj).RenovarEntregaSedeAsync(lote.Entrega.Token, liberar: false);

        Assert.True(r.IsSuccess, r.Error);
        Assert.NotEqual(lote.Entrega.Token, r.Value!.Token);
        db.ChangeTracker.Clear();
        var fila = await db.AsignacionesChofer.AsNoTracking().SingleAsync();
        Assert.Equal(r.Value.Token, fila.TokenEntregaSede);
        // La toma vencida no vuelve a contar con el código nuevo.
        Assert.Null(fila.EscaneoSedePorUsuarioId);
        Assert.Null(fila.NombreEscaneoSede);
        Assert.Null(fila.FechaEscaneoSede);
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
        var luis = await TomaQrSedeTests.Luis(db, reloj).ObtenerLotePorTokenAsync(r.Value.Token, Celular);
        Assert.True(luis.IsSuccess, luis.Error);
        Assert.Equal("Luis Peña", luis.Value!.EscaneadoPor);
    }

    // ------------------------------------------------------------------ Liberar (superadministrador)

    [Fact]
    public async Task LiberarPorEnvio_Superadmin_BorraTomaDeTodoElLoteYRegistra()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envios = new[] { await RecepcionSedeConfirmarTests.EnCaminoAsync(e), await RecepcionSedeConfirmarTests.EnCaminoAsync(e) };
        var lote = await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envios);
        Assert.True((await TomaQrSedeTests.Carmen(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);

        var r = await Superadmin(db).LiberarPorEnvioAsync(envios[1].EnvioId);

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        Assert.All(await db.AsignacionesChofer.AsNoTracking().ToListAsync(), x =>
        {
            // El código no cambia: el chofer vuelve a mostrar el mismo QR.
            Assert.Equal(lote.Token, x.TokenEntregaSede);
            Assert.Equal(lote.Codigo, x.CodigoEntregaSede);
            Assert.Null(x.EscaneoSedePorUsuarioId);
            Assert.Null(x.NombreEscaneoSede);
            Assert.Null(x.FechaEscaneoSede);
        });
        var liberados = await db.EventosCustodia.Where(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado).ToListAsync();
        Assert.Equal(envios.Select(x => x.EnvioId).Order(), liberados.Select(x => x.EnvioId).Order());
        Assert.All(liberados, x => Assert.Equal("Liberado por Sonia Admin; Carmen Rosario ya no puede confirmar.", x.Observaciones));
        Assert.True((await TomaQrSedeTests.Luis(db).ObtenerLotePorTokenAsync(lote.Token, Celular)).IsSuccess);
    }

    [Fact]
    public async Task LiberarPorEnvio_SinToma_Conflict()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        await TomaQrSedeTests.EntregarAsync(db, TimeProvider.System, envio);

        var r = await Superadmin(db).LiberarPorEnvioAsync(envio.EnvioId);

        Assert.Equal((ErrorType.Conflict, "Esta entrega no está tomada."), (r.ErrorType, r.Error));
        Assert.False(await db.EventosCustodia.AnyAsync(x => x.Tipo == TiposEventoCustodia.EscaneoLiberado));
    }

    [Fact]
    public async Task LiberarPorEnvio_SinLote_NotFound()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        // En camino: todavía no hay entrega en la sede.
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);

        var enCamino = await Superadmin(db).LiberarPorEnvioAsync(envio.EnvioId);
        var inexistente = await Superadmin(db).LiberarPorEnvioAsync(987654);

        Assert.Equal(ErrorType.NotFound, enCamino.ErrorType);
        Assert.Equal(ErrorType.NotFound, inexistente.ErrorType);
    }

    // ------------------------------------------------------------------ Código reemplazado

    [Fact]
    public async Task Estado_ConTokenViejo_CodigoReemplazado()
    {
        // El panel pregunta con su token: si el lote ya tiene otro (se generó otro código desde
        // otro lugar), el código que muestra ya no sirve y tiene que pedir el vigente.
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var reloj = new RelojDePrueba(Inicio);
        var lote = await TomadoAsync(db, e, reloj);
        var nuevo = await Chofer(db, reloj).RenovarEntregaSedeAsync(lote.Entrega.Token, liberar: true);
        Assert.True(nuevo.IsSuccess, nuevo.Error);

        var viejo = await Chofer(db, reloj).EstadoEntregaSedeAsync([lote.EnvioId], lote.Entrega.Token);
        var vigente = await Chofer(db, reloj).EstadoEntregaSedeAsync([lote.EnvioId], nuevo.Value!.Token);
        var sinToken = await Chofer(db, reloj).EstadoEntregaSedeAsync([lote.EnvioId]);

        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null, CodigoReemplazado: true), viejo.Value);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), vigente.Value);
        Assert.Equal(new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null), sinToken.Value);
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>Un envío entregado en la sede por Ramón y tomado por Carmen al instante.</summary>
    private static async Task<(int EnvioId, EntregaSedeResponse Entrega)> TomadoAsync(
        SistemaEnviosDbContext db, EscenarioCustodia e, TimeProvider reloj)
    {
        var envio = await RecepcionSedeConfirmarTests.EnCaminoAsync(e);
        var entrega = await TomaQrSedeTests.EntregarAsync(db, reloj, envio);
        Assert.True((await TomaQrSedeTests.Carmen(db, reloj).ObtenerLotePorTokenAsync(entrega.Token, Celular)).IsSuccess);
        return (envio.EnvioId, entrega);
    }

    private static async Task<EnvioChoferItem> Item(SistemaEnviosDbContext db, TimeProvider reloj)
    {
        var r = await Chofer(db, reloj).ListarMisEnviosAsync();
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!.Grupos.SelectMany(x => x.Envios).Single();
    }

    private static RecepcionSedeService Superadmin(SistemaEnviosDbContext db) =>
        TomaQrSedeTests.Usuario(db, Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001"), "Sonia Admin", "Programador Senior");

    private static ChoferService Chofer(SistemaEnviosDbContext db, TimeProvider? reloj = null, IUserContext? usuario = null) =>
        new(db, new UnitOfWork(db), usuario ?? CambioDeChoferEnRutaTests.ChoferRamon(), new MaquinaEstados(db),
            new RegistroCustodia(db), reloj ?? TimeProvider.System,
            new ConfirmarEntregaRequestValidator(), new RechazarEntregaRequestValidator());
}
