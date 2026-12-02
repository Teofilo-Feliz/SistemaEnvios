using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// La filial recibe lo que trae el chofer en «Recibir envíos» (<see cref="RecepcionFilialService"/>):
/// la pantalla de recepciones de siempre ya no recibe lo que viene hacia una filial.
/// </summary>
internal static class RecepcionFilialDePrueba
{
    internal static readonly DatosDispositivo Telefono = new("10.4.5.6", "iPhone", null, null);
    internal const string Motivo = "El chofer no tenía batería.";

    /// <summary>Por defecto, un usuario Global (la filial de destino no hace falta mapearla).</summary>
    internal static RecepcionFilialService Servicio(SistemaEnviosDbContext db, IUserContext? usuario = null,
        TimeProvider? reloj = null, bool permitirEntregaPropia = false)
    {
        usuario ??= FakeUserContext.Global(EscenarioCustodia.UsuarioFilial);
        var alcance = AlcanceDePrueba.Crear(db, usuario);
        return new RecepcionFilialService(db, new UnitOfWork(db), usuario, alcance, new RegistroCustodia(db),
            reloj ?? TimeProvider.System, new CasoEquipoService(db, new UnitOfWork(db), usuario, alcance),
            new RecibirEnFilialRequestValidator(),
            Options.Create(new RecepcionSedeOpciones { PermitirConfirmarEntregaPropia = permitirEntregaPropia }),
            NullLogger<RecepcionFilialService>.Instance);
    }

    /// <summary>Los equipos que la filial tiene que verificar (no los reportados como faltantes en el camino).</summary>
    internal static Task<List<int>> EquiposAsync(SistemaEnviosDbContext db, int envioId) => db.EnvioEquipos.AsNoTracking()
        .Where(x => x.EnvioId == envioId
            && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
        .OrderBy(x => x.EnvioEquipoId)
        .Select(x => x.EnvioEquipoId)
        .ToListAsync();

    internal static RecibirEnFilialRequest Pedido(ViaRecepcionFilialEnum via, Guid? token, string? motivo, params RecogerEnvioRequest[] envios) =>
        new() { Via = via, Token = token, Motivo = motivo, Envios = [.. envios] };

    /// <summary>Todos los equipos de cada envío con el mismo resultado (Recibido, si no se indica).</summary>
    internal static async Task<RecibirEnFilialRequest> TodoAsync(SistemaEnviosDbContext db, ViaRecepcionFilialEnum via,
        int[] envioIds, Guid? token = null, string? motivo = null,
        ResultadoRecogidaEquipoEnum resultado = ResultadoRecogidaEquipoEnum.Recibido, string? comentario = null)
    {
        var lista = new List<RecogerEnvioRequest>();
        foreach (var id in envioIds)
            lista.Add(new RecogerEnvioRequest
            {
                EnvioId = id,
                Equipos = [.. (await EquiposAsync(db, id)).Select(x => new EquipoRecogidoRequest
                {
                    EnvioEquipoId = x,
                    Resultado = resultado,
                    Comentario = resultado == ResultadoRecogidaEquipoEnum.Recibido ? null : comentario ?? "Llegó con la pantalla partida."
                })]
            });
        return Pedido(via, token, motivo, [.. lista]);
    }

    /// <summary>Sin el código del chofer, con motivo: vale desde EN_TRANSITO y desde PENDIENTE_RECEPCION_FILIAL.</summary>
    internal static async Task<Result<RecibirEnFilialResponse>> RecibirSinQrAsync(SistemaEnviosDbContext db, int envioId,
        ResultadoRecogidaEquipoEnum resultado = ResultadoRecogidaEquipoEnum.Recibido, string? comentario = null,
        IUserContext? usuario = null, TimeProvider? reloj = null)
    {
        var pedido = await TodoAsync(db, ViaRecepcionFilialEnum.SinQr, [envioId], motivo: Motivo, resultado: resultado, comentario: comentario);
        return await Servicio(db, usuario, reloj).RecibirAsync(pedido, Telefono);
    }

    /// <summary>Con el código que la entrega del chofer dejó en su asignación (Codigo: lo escribió la filial).</summary>
    internal static async Task<Result<RecibirEnFilialResponse>> RecibirConCodigoAsync(SistemaEnviosDbContext db, int envioId,
        ResultadoRecogidaEquipoEnum resultado = ResultadoRecogidaEquipoEnum.Recibido, string? comentario = null,
        IUserContext? usuario = null)
    {
        var token = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.EnvioId == envioId && x.Activa).Select(x => x.TokenEntregaSede).SingleAsync();
        var pedido = await TodoAsync(db, ViaRecepcionFilialEnum.Codigo, [envioId], token, resultado: resultado, comentario: comentario);
        return await Servicio(db, usuario).RecibirAsync(pedido, Telefono);
    }
}
