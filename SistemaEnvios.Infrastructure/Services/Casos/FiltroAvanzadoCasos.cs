using System.Linq.Expressions;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Filtros;

namespace SistemaEnvios.Infrastructure.Services.Casos;

/// <summary>
/// Los campos del filtro de "Equipos fuera de la filial". Cada fila es la apertura de un caso;
/// las claves son las de FrontEnd/src/config/equiposFueraFilterFields.js.
/// </summary>
public static class FiltroAvanzadoCasos
{
    public static Result<Expression<Func<EnvioEquipo, bool>>?> Construir(string? filtro, SistemaEnviosDbContext db) =>
        new FiltroAvanzado<EnvioEquipo>()
            .Texto("numeroSerie", x => x.Equipo.NumeroSerie)
            .Texto("codigoActivo", x => x.Equipo.CodigoActivo)
            .Texto("marca", x => x.Equipo.Marca)
            .Texto("modelo", x => x.Equipo.Modelo)
            .Texto("numeroTicket", x => x.NumeroTicket)
            .Seleccion("tipoEquipoId", x => x.Equipo.TipoEquipoId)
            // El estado del equipo es el del envío de su movimiento más reciente dentro del caso.
            .Seleccion("estadoEnvioId", x => db.EnvioEquipos
                .Where(y => y.EnvioEquipoId == x.EnvioEquipoId || y.EnvioEquipoOrigenId == x.EnvioEquipoId)
                .OrderByDescending(y => y.EnvioEquipoId)
                .Select(y => (int?)y.Envio.EstadoEnvioId)
                .FirstOrDefault())
            .Global(
                x => x.Equipo.NumeroSerie,
                x => x.Equipo.CodigoActivo,
                x => x.Equipo.Marca,
                x => x.Equipo.Modelo,
                x => x.Equipo.TipoEquipo.Nombre,
                x => x.NumeroTicket)
            .Construir(filtro);
}
