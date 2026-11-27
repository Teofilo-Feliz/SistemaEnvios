using System.Linq.Expressions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Services.Filtros;

namespace SistemaEnvios.Infrastructure.Services.Envios;

/// <summary>
/// Los campos del filtro avanzado de envíos (la pantalla de Envíos y la de Transportación).
/// Las claves son las de FrontEnd/src/config/filterFields.js.
/// </summary>
public static class FiltroAvanzadoEnvios
{
    private static readonly FiltroAvanzado<Envio> Filtro = new FiltroAvanzado<Envio>()
        .Texto("numeroEnvio", x => x.NumeroEnvio)
        .Texto("observaciones", x => x.Observaciones)
        .Seleccion("estadoEnvioId", x => x.EstadoEnvioId)
        .Seleccion("ubicacionOrigenId", x => x.UbicacionOrigenId)
        .Seleccion("ubicacionDestinoId", x => x.UbicacionDestinoId)
        .Seleccion("direccion", x => (int)x.Direccion)
        // Sin transporte todavía: no "es" ningún tipo, y por eso sí "no es" cualquiera.
        .Seleccion("tipoTransporteId", x => x.Transporte != null ? x.Transporte.TipoTransporteId : null)
        .Numero("envioId", x => x.EnvioId)
        // Por código de etapa: lo usan los accesos directos del tablero (?estado=EN_TRANSITO).
        .Texto("estadoCodigo", x => x.EstadoEnvio.Codigo)
        .Global(
            x => x.NumeroEnvio,
            x => x.Observaciones,
            x => x.UbicacionOrigen.Nombre,
            x => x.UbicacionDestino.Nombre,
            x => x.EstadoEnvio.Nombre,
            x => x.Transporte != null ? x.Transporte.TipoTransporte.Nombre : null);

    public static Result<Expression<Func<Envio, bool>>?> Construir(string? filtro) => Filtro.Construir(filtro);
}
