using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Services.Configuracion;
using static SistemaEnvios.Tests.Services.Custodia.CambioDeChoferEnRutaTests;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Varios envíos salen juntos con el mismo chofer y un solo QR. Asignar es todo o nada; después
/// cada envío se confirma o rechaza por separado.
/// </summary>
public sealed class SalidaChoferTests
{
    private static Task<Envio> EsperandoChoferAsync(EscenarioCustodia e) =>
        e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial, conTransporte: false);

    private static EntregarSalidaRequest Salida(ChoferInterno chofer, params Envio[] envios) =>
        new() { ChoferInternoId = chofer.ChoferInternoId, EnvioIds = envios.Select(x => x.EnvioId).ToList() };

    [Fact]
    public async Task Salida_EntregaTodosConUnMismoQr()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EsperandoChoferAsync(e);
        var dos = await EsperandoChoferAsync(e);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno, dos));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Entregas.Count);
        var asignaciones = await db.AsignacionesChofer.ToListAsync();
        Assert.Equal(2, asignaciones.Count);
        Assert.All(asignaciones, x => Assert.Equal(r.Value.TokenSalida, x.TokenSalida));
        Assert.All(asignaciones, x => Assert.Equal(e.Chofer.ChoferInternoId, x.ChoferInternoId));
        Assert.All(asignaciones, x => Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, x.Resultado));
        Assert.NotEqual(asignaciones[0].TokenQr, asignaciones[1].TokenQr);
        Assert.Equal(2, await db.Transportes.CountAsync(x => x.Interno!.ChoferInternoId == e.Chofer.ChoferInternoId));
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(uno)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(dos)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Salida_UnoInvalido_NingunoSale()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var bien = await EsperandoChoferAsync(e);
        var sinEquipos = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial,
            equipos: 0, conTransporte: false);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, bien, sinEquipos));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Contains(sinEquipos.NumeroEnvio, r.Error);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.AsignacionesChofer.ToListAsync());
        Assert.Empty(await db.Transportes.ToListAsync());
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(bien)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task Salida_SinEnviosOMasDelLimite_Validacion()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var vacia = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer));
        var demasiados = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(new EntregarSalidaRequest
        {
            ChoferInternoId = e.Chofer.ChoferInternoId,
            EnvioIds = Enumerable.Range(1, ParametrosSistemaPorOmision.MaxEnviosPorSalida + 1).ToList()
        });

        Assert.Equal(ErrorType.Validation, vacia.ErrorType);
        Assert.Equal(ErrorType.Validation, demasiados.ErrorType);
    }

    [Fact]
    public async Task Salida_UsaElMaximoConfigurado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EsperandoChoferAsync(e);
        var dos = await EsperandoChoferAsync(e);
        var tres = await EsperandoChoferAsync(e);
        // Configuración → Límites de operación: 2 envíos por salida.
        await ParametrosDePrueba.FijarAsync(db, ParametrosSistemaCodigos.MaxEnviosPorSalida, 2);

        var demasiados = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno, dos, tres));
        Assert.Equal((ErrorType.Validation, "Una salida admite hasta 2 envíos."), (demasiados.ErrorType, demasiados.Error));
        Assert.Empty(await db.AsignacionesChofer.ToListAsync());

        var caben = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno, dos));
        Assert.True(caben.IsSuccess, caben.Error);
    }

    [Fact]
    public async Task Salida_SinElParametro_ElMaximoDeSiempre()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(new EntregarSalidaRequest
        {
            ChoferInternoId = e.Chofer.ChoferInternoId, EnvioIds = Enumerable.Range(1, 16).ToList()
        });

        Assert.Equal("Una salida admite hasta 15 envíos.", r.Error);
    }

    [Fact]
    public async Task Chofer_AbreLaSalida_VeCadaEnvioYQuedaElEscaneo()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EsperandoChoferAsync(e);
        var dos = await EsperandoChoferAsync(e);
        var salida = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno, dos));

        var r = await Choferes(db, ChoferRamon()).AbrirSalidaAsync(salida.Value!.TokenSalida, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(2, r.Value!.Entregas.Count);
        Assert.All(r.Value.Entregas, x => Assert.Equal(2, x.Equipos.Count));
        Assert.All(await db.AsignacionesChofer.ToListAsync(), x => Assert.NotNull(x.FechaPrimerEscaneo));
    }

    [Fact]
    public async Task OtroChofer_NoAbreLaSalida()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EsperandoChoferAsync(e);
        var salida = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno));

        var r = await Choferes(db, ChoferJose()).AbrirSalidaAsync(salida.Value!.TokenSalida, Flota);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
        Assert.Null((await db.AsignacionesChofer.SingleAsync()).FechaPrimerEscaneo);
    }

    /// <summary>
    /// El chofer no lo recibió y el envío volvió a esperar chofer: tiene que poder salir de nuevo,
    /// con otro chofer o con el mismo. Conserva el transporte de la salida rechazada, y antes eso
    /// bastaba para rechazarlo ("ya tiene transporte registrado"): quedaba sin salida posible.
    /// </summary>
    [Fact]
    public async Task RechazadoPorElChofer_SePuedeAsignarANuevoChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await EsperandoChoferAsync(e);
        var primera = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, envio));
        var rechazo = await Choferes(db, ChoferRamon()).RechazarEntregaAsync(primera.Value!.Entregas[0].Entrega.TokenQr,
            new RechazarEntregaRequest { Motivo = "No es mi ruta." }, Flota);
        Assert.True(rechazo.IsSuccess, rechazo.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.OtroChofer, envio));

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
        var transporte = await db.Transportes.Include(x => x.Interno).SingleAsync();
        Assert.Equal(e.OtroChofer.ChoferInternoId, transporte.Interno!.ChoferInternoId);
        Assert.Equal(e.OtroChofer.NombreCompleto, transporte.Interno.NombreChoferAlMomento);
        var activa = await db.AsignacionesChofer.SingleAsync(x => x.Activa);
        Assert.Equal(e.OtroChofer.ChoferInternoId, activa.ChoferInternoId);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, activa.Resultado);
    }

    /// <summary>Un envío con un transporte privado no se cuela por la reasignación.</summary>
    [Fact]
    public async Task ConTransportePrivado_NoSaleConChofer()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.EnTransportacion, DireccionEnvioEnum.HaciaFilial, privado: true);

        var r = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, envio));

        Assert.True(r.IsFailure);
        Assert.Empty(await db.AsignacionesChofer.ToListAsync());
        Assert.Equal(EstadoEnvioCodigos.EnTransportacion, (await e.RecargarAsync(envio)).EstadoEnvio.Codigo);
    }

    [Fact]
    public async Task CadaEnvio_SeConfirmaPorSeparado()
    {
        await using var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var uno = await EsperandoChoferAsync(e);
        var dos = await EsperandoChoferAsync(e);
        var salida = await Entregas(db, Transportacion()).EntregarEnSalidaAsync(Salida(e.Chofer, uno, dos));
        var abierta = await Choferes(db, ChoferRamon()).AbrirSalidaAsync(salida.Value!.TokenSalida, Flota);
        var primera = abierta.Value!.Entregas.Single(x => x.EnvioId == uno.EnvioId);

        var r = await Choferes(db, ChoferRamon()).ConfirmarEntregaAsync(primera.TokenQr,
            new ConfirmarEntregaRequest { EnvioEquipoIds = primera.Equipos.Select(x => x.EnvioEquipoId).ToList() }, Flota);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(EstadoEnvioCodigos.EnTransito, (await e.RecargarAsync(uno)).EstadoEnvio.Codigo);
        Assert.Equal(EstadoEnvioCodigos.EntregadoAChofer, (await e.RecargarAsync(dos)).EstadoEnvio.Codigo);
        var estado = await Entregas(db, Transportacion()).ObtenerSalidaAsync(salida.Value.TokenSalida);
        Assert.Equal(ResultadoAsignacionChoferEnum.Confirmada, estado.Value!.Entregas.Single(x => x.Entrega.EnvioId == uno.EnvioId).Entrega.Resultado);
        Assert.Equal(ResultadoAsignacionChoferEnum.Pendiente, estado.Value.Entregas.Single(x => x.Entrega.EnvioId == dos.EnvioId).Entrega.Resultado);
    }
}
