using System.Linq.Expressions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Filtros;

namespace SistemaEnvios.Infrastructure.Services.Equipos;

/// <summary>
/// Los campos del filtro avanzado de la pantalla de Equipos. Las claves son las de
/// FrontEnd/src/config/equipmentFilterFields.js.
/// </summary>
public static class FiltroAvanzadoEquipos
{
    public static Result<Expression<Func<Equipo, bool>>?> Construir(string? filtro, SistemaEnviosDbContext db) =>
        new FiltroAvanzado<Equipo>()
            .Texto("numeroSerie", x => x.NumeroSerie)
            .Texto("codigoActivo", x => x.CodigoActivo)
            .Texto("marca", x => x.Marca)
            .Texto("modelo", x => x.Modelo)
            .Texto("observaciones", x => x.Observaciones)
            .Seleccion("tipoEquipoId", x => x.TipoEquipoId)
            // Dónde está físicamente (PresenciaDeEquipos): lo que ya salió en un envío no está ahí,
            // y lo que ya llegó sí, aunque su ubicación guardada se mueva recién al recibirlo.
            .Personalizado("ubicacionActualId", (operador, valor) =>
            {
                if (!int.TryParse(valor, out var ubicacionId))
                    throw FiltroInvalidoException.ValorNoValido(valor);
                // Físicamente ahí: lo que no ha salido, más lo que ya llegó aunque falte recibirlo.
                var esta = PresenciaDeEquipos.FisicamenteEn(db, ubicacionId);
                return operador switch
                {
                    "equals" => esta,
                    "notEquals" => Expression.Lambda<Func<Equipo, bool>>(Expression.Not(esta.Body), esta.Parameters),
                    _ => throw FiltroInvalidoException.OperadorNoAplica()
                };
            })
            // En la filial (en el local) o fuera de ella (salió y no ha vuelto: caso abierto).
            .Personalizado("dondeEsta", (operador, valor) =>
            {
                var es = valor switch
                {
                    "enFilial" => PresenciaDeEquipos.EnSuFilial(db),
                    "fuera" => PresenciaDeEquipos.FueraDeSuFilial(db),
                    _ => throw FiltroInvalidoException.ValorNoValido(valor)
                };
                return operador switch
                {
                    "equals" => es,
                    "notEquals" => Expression.Lambda<Func<Equipo, bool>>(Expression.Not(es.Body), es.Parameters),
                    _ => throw FiltroInvalidoException.OperadorNoAplica()
                };
            })
            .Numero("equipoId", x => x.EquipoId)
            .Global(
                x => x.NumeroSerie,
                x => x.CodigoActivo,
                x => x.Marca,
                x => x.Modelo,
                x => x.TipoEquipo.Nombre,
                x => x.UbicacionActual.Nombre)
            .Construir(filtro);
}
