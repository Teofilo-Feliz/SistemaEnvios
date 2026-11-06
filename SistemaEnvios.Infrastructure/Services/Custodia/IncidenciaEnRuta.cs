using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Un problema en el camino, lo reporte el chofer o Transportación: el envío pasa a
/// INCIDENCIA_TRANSPORTACION con el mismo chofer, queda la incidencia (general, y una por equipo si
/// faltan o se dañaron equipos) y Transportación recibe el aviso. Qué hacer después lo decide
/// Transportación: sigue el mismo chofer o se lo pasa a otro.
/// </summary>
internal static class IncidenciaEnRuta
{
    /// <summary>No guarda. <paramref name="activa"/> es la asignación confirmada del chofer, con su ChoferInterno.</summary>
    public static async Task<Result> ReportarAsync(
        SistemaEnviosDbContext db, MaquinaEstados maquina, RegistroCustodia registro,
        Envio envio, AsignacionChofer activa, ReportarIncidenciaRequest request,
        Guid usuarioId, DateTime fecha, DatosDispositivo? dispositivo, string quienReporta, CancellationToken ct)
    {
        // Cualquier tipo activo del catálogo; los del ámbito "por equipo" piden además qué equipos.
        var catalogo = await CatalogoTiposIncidencia.BuscarActivoAsync(db, request.Tipo, null, ct);
        if (catalogo is null)
            return Result.Failure("Seleccione el tipo de incidencia.", ErrorType.Validation);
        var tipo = catalogo.Codigo;
        var porEquipo = catalogo.Ambito == AmbitosIncidencia.Equipo;
        var descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
        if (descripcion is null) return Result.Failure("Describe qué pasó.", ErrorType.Validation);
        if (descripcion.Length > 2000)
            return Result.Failure("La descripción no puede exceder los 2000 caracteres.", ErrorType.Validation);

        // En los tipos del tramo la lista de equipos no significa nada.
        var equipos = porEquipo ? (request.EnvioEquipoIds ?? []).Distinct().ToList() : [];
        if (porEquipo && equipos.Count == 0)
            return Result.Failure("Indica qué equipos faltan o llegaron dañados.", ErrorType.Validation);
        if (equipos.Count > 0)
        {
            var delEnvio = await db.EnvioEquipos.CountAsync(x => x.EnvioId == envio.EnvioId && equipos.Contains(x.EnvioEquipoId), ct);
            if (delEnvio != equipos.Count)
                return Result.Failure("Uno de los equipos indicados no pertenece al envío.", ErrorType.Validation);
        }

        if (envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnTransito)
            return Result.Failure("Solo se puede reportar un problema de un envío que va en camino.", ErrorType.Conflict);

        var chofer = activa.ChoferInterno.NombreCompleto;
        var paso = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.IncidenciaEnTransportacion, usuarioId, fecha,
            $"Problema en el camino con el chofer {chofer}, reportado por {quienReporta}: {descripcion}", ct);
        if (paso.IsFailure) return paso;

        var general = Nueva(envio.EnvioId, activa.TransporteId, null, tipo, descripcion, usuarioId, fecha);
        db.Incidencias.Add(general);
        foreach (var equipo in equipos)
            db.Incidencias.Add(Nueva(envio.EnvioId, activa.TransporteId, equipo, tipo, descripcion, usuarioId, fecha));
        activa.Incidencia = general;

        registro.Registrar(envio.EnvioId, TiposEventoCustodia.IncidenciaEnRuta, usuarioId, fecha,
            activa.AsignacionChoferId, activa.ChoferInternoId, dispositivo, $"{tipo}: {descripcion}");
        db.Notificaciones.Add(AvisosDeCustodia.ProblemaEnRuta(envio, chofer, catalogo.Nombre, descripcion, fecha));
        return Result.Success();
    }

    /// <remarks>
    /// Una incidencia es del tramo (TransporteId) o de un equipo (EnvioEquipoId), nunca de las dos
    /// cosas: lo exige CK_Incidencias_UnSoloAlcance. La del equipo se ata al tramo por la general.
    /// </remarks>
    private static Incidencia Nueva(int envioId, int transporteId, int? envioEquipoId, string tipo, string descripcion, Guid usuarioId, DateTime fecha) => new()
    {
        EnvioId = envioId,
        TransporteId = envioEquipoId is null ? transporteId : null,
        EnvioEquipoId = envioEquipoId,
        Tipo = tipo,
        Descripcion = descripcion,
        FechaCreacion = fecha,
        UsuarioCreacionId = usuarioId
    };
}
