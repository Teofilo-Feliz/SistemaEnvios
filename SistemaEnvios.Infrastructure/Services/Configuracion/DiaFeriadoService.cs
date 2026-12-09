using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Configuracion;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <inheritdoc cref="IDiaFeriadoService"/>
/// <remarks>
/// Los días y el interruptor viven en ParametrosSistema, pero no se editan con el cambio genérico
/// de parámetros (no están entre sus editables): así solo este servicio los guarda y siempre olvida
/// el calendario recordado. Su constancia va a CambiosConfiguracion con texto legible ("Lunes a
/// sábado") y no a ParametrosSistemaHistorial, que la mostraría como número y entre las alertas.
/// Los feriados se borran de verdad; la constancia queda en el historial.
/// </remarks>
public sealed class DiaFeriadoService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    ICalendarioLaboralService calendario,
    TimeProvider reloj) : IDiaFeriadoService
{
    private const int LargoNombre = 100;
    private const int TodaLaSemana = 0b111_1111;
    private const string ElementoDias = "Días laborables";
    private const string ElementoModo = "Las alertas cuentan solo días laborables";
    private const string ElementoFeriado = "Día feriado";
    private const string FechaRepetida = "Ya hay un feriado en esa fecha.";
    private const string FaltaScript =
        "Faltan los parámetros del calendario laboral en la base. Ejecute el script 20261209_CalendarioLaboral.sql.";
    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";

    private static readonly string[] NombresDias = ["lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo"];

    // ───────────────────────── Lectura ─────────────────────────

    /// <remarks>
    /// Lee la base y no el calendario recordado: la pantalla tiene que mostrar lo guardado. Sin las
    /// filas no inventa el valor por omisión (el interruptor caería apagado aunque el script lo
    /// siembre encendido): avisa que falta el script.
    /// </remarks>
    public async Task<Result<CalendarioLaboralResponse>> ObtenerAsync(CancellationToken ct = default)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return Result<CalendarioLaboralResponse>.Failure(permitido.Error!, permitido.ErrorType);

        var valores = await db.ParametrosSistema.AsNoTracking()
            .Where(x => x.Codigo == ParametrosSistemaCodigos.DiasLaborables || x.Codigo == ParametrosSistemaCodigos.AlertasSoloTiempoLaboral)
            .ToDictionaryAsync(x => x.Codigo, x => x.Valor, ct);
        if (!valores.TryGetValue(ParametrosSistemaCodigos.DiasLaborables, out var dias)
            || !valores.TryGetValue(ParametrosSistemaCodigos.AlertasSoloTiempoLaboral, out var modo))
            return Result<CalendarioLaboralResponse>.Failure(FaltaScript, ErrorType.Conflict);

        var feriados = await db.DiasFeriados.AsNoTracking()
            .OrderBy(x => x.Fecha)
            .Select(x => new DiaFeriadoResponse(x.DiaFeriadoId, x.Fecha, x.Nombre))
            .ToListAsync(ct);
        return Result<CalendarioLaboralResponse>.Success(new CalendarioLaboralResponse(dias, modo == 1, feriados));
    }

    // ───────────────────────── Días y modo ─────────────────────────

    public async Task<Result> CambiarDiasAsync(int diasLaborables, CancellationToken ct = default)
    {
        var permitido = await PuedeCambiarAsync(ct);
        if (permitido.IsFailure) return permitido;
        // Una máscara en cero no detiene las alertas (TiempoLaboral cuenta reloj), pero sería un
        // calendario que no dice nada: se pide al menos un día.
        if (diasLaborables == 0) return Result.Failure("Marque al menos un día laborable.", ErrorType.Validation);
        if (diasLaborables is < 0 or > TodaLaSemana)
            return Result.Failure("Los días laborables no son válidos.", ErrorType.Validation);

        return await CambiarParametroAsync(ParametrosSistemaCodigos.DiasLaborables, diasLaborables, ElementoDias, DescribirDias, ct);
    }

    public async Task<Result> CambiarModoAsync(bool activo, CancellationToken ct = default)
    {
        var permitido = await PuedeCambiarAsync(ct);
        if (permitido.IsFailure) return permitido;

        return await CambiarParametroAsync(ParametrosSistemaCodigos.AlertasSoloTiempoLaboral, activo ? 1 : 0, ElementoModo,
            v => v == 1 ? "Encendido" : "Apagado", ct);
    }

    private async Task<Result> CambiarParametroAsync(
        string codigo, int nuevo, string elemento, Func<int, string> texto, CancellationToken ct)
    {
        var parametro = await db.ParametrosSistema.FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (parametro is null) return Result.Failure(FaltaScript, ErrorType.Conflict);
        if (parametro.Valor == nuevo) return Result.Success();

        var usuarioId = usuario.UserId!.Value;
        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.CalendarioLaboral, elemento,
            texto(parametro.Valor), texto(nuevo), usuarioId, fecha);
        parametro.Valor = nuevo;
        parametro.FechaModificacion = fecha;
        parametro.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct);
    }

    // ───────────────────────── Feriados ─────────────────────────

    public async Task<Result<int>> AgregarFeriadoAsync(GuardarDiaFeriadoRequest request, CancellationToken ct = default)
    {
        var permitido = await PuedeCambiarAsync(ct);
        if (permitido.IsFailure) return Result<int>.Failure(permitido.Error!, permitido.ErrorType);
        var (datos, error) = Validar(request);
        if (error is not null) return Result<int>.Failure(error, ErrorType.Validation);
        var (fechaFeriado, nombre) = datos;
        if (await db.DiasFeriados.AnyAsync(x => x.Fecha == fechaFeriado, ct))
            return Result<int>.Failure(FechaRepetida, ErrorType.Validation);

        var usuarioId = usuario.UserId!.Value;
        var fecha = reloj.GetUtcNow().UtcDateTime;
        var feriado = new DiaFeriado { Fecha = fechaFeriado, Nombre = nombre, FechaCreacion = fecha, UsuarioCreacionId = usuarioId };
        db.DiasFeriados.Add(feriado);
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.CalendarioLaboral, ElementoFeriado,
            null, Describir(fechaFeriado, nombre), usuarioId, fecha);
        var guardado = await GuardarAsync(ct, esFeriado: true);
        return guardado.IsFailure
            ? Result<int>.Failure(guardado.Error!, guardado.ErrorType)
            : Result<int>.Success(feriado.DiaFeriadoId);
    }

    public async Task<Result> ActualizarFeriadoAsync(int diaFeriadoId, GuardarDiaFeriadoRequest request, CancellationToken ct = default)
    {
        var permitido = await PuedeCambiarAsync(ct);
        if (permitido.IsFailure) return permitido;
        var feriado = await db.DiasFeriados.FirstOrDefaultAsync(x => x.DiaFeriadoId == diaFeriadoId, ct);
        if (feriado is null) return Result.Failure("El feriado no existe.", ErrorType.NotFound);
        var (datos, error) = Validar(request);
        if (error is not null) return Result.Failure(error, ErrorType.Validation);
        var (fechaFeriado, nombre) = datos;
        if (feriado.Fecha == fechaFeriado && feriado.Nombre == nombre) return Result.Success();
        if (await db.DiasFeriados.AnyAsync(x => x.DiaFeriadoId != diaFeriadoId && x.Fecha == fechaFeriado, ct))
            return Result.Failure(FechaRepetida, ErrorType.Validation);

        var usuarioId = usuario.UserId!.Value;
        var fecha = reloj.GetUtcNow().UtcDateTime;
        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.CalendarioLaboral, ElementoFeriado,
            Describir(feriado.Fecha, feriado.Nombre), Describir(fechaFeriado, nombre), usuarioId, fecha);
        feriado.Fecha = fechaFeriado;
        feriado.Nombre = nombre;
        feriado.FechaModificacion = fecha;
        feriado.UsuarioModificacionId = usuarioId;
        return await GuardarAsync(ct, esFeriado: true);
    }

    public async Task<Result> QuitarFeriadoAsync(int diaFeriadoId, CancellationToken ct = default)
    {
        var permitido = await PuedeCambiarAsync(ct);
        if (permitido.IsFailure) return permitido;
        var feriado = await db.DiasFeriados.FirstOrDefaultAsync(x => x.DiaFeriadoId == diaFeriadoId, ct);
        if (feriado is null) return Result.Failure("El feriado no existe.", ErrorType.NotFound);

        RegistroConfiguracion.Registrar(db, SeccionesConfiguracion.CalendarioLaboral, ElementoFeriado,
            Describir(feriado.Fecha, feriado.Nombre), "Quitado", usuario.UserId!.Value, reloj.GetUtcNow().UtcDateTime);
        db.DiasFeriados.Remove(feriado);
        return await GuardarAsync(ct);
    }

    // ───────────────────────── Apoyo ─────────────────────────

    private async Task<Result> PuedeCambiarAsync(CancellationToken ct)
    {
        var permitido = await SoloGlobal.VerificarAsync(alcance, ct);
        if (permitido.IsFailure) return permitido;
        return usuario.UserId is null ? Result.Failure(SinUsuario, ErrorType.Unauthorized) : Result.Success();
    }

    private static ((DateOnly Fecha, string Nombre) Datos, string? Error) Validar(GuardarDiaFeriadoRequest request)
    {
        if (request.Fecha is not DateOnly fecha) return (default, "Indique la fecha del feriado.");
        var nombre = string.IsNullOrWhiteSpace(request.Nombre) ? null : Regex.Replace(request.Nombre.Trim(), @"\s+", " ");
        if (nombre is null) return (default, "Escriba el nombre del feriado.");
        if (nombre.Length > LargoNombre) return (default, $"El nombre no puede exceder los {LargoNombre} caracteres.");
        return ((fecha, nombre), null);
    }

    private static string Describir(DateOnly fecha, string nombre) =>
        $"{fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} · {nombre}";

    /// <summary>
    /// La máscara como la lee la gente: "Lunes a sábado" si los días van seguidos (tres o más),
    /// si no, la lista ("Lunes, miércoles y viernes").
    /// </summary>
    internal static string DescribirDias(int mascara)
    {
        var dias = Enumerable.Range(0, 7).Where(i => (mascara & (1 << i)) != 0).ToList();
        if (dias.Count == 0) return "Ninguno";
        string texto;
        if (dias.Count >= 3 && dias[^1] - dias[0] == dias.Count - 1)
            texto = $"{NombresDias[dias[0]]} a {NombresDias[dias[^1]]}";
        else
        {
            var nombres = dias.Select(i => NombresDias[i]).ToList();
            texto = nombres.Count == 1 ? nombres[0] : $"{string.Join(", ", nombres[..^1])} y {nombres[^1]}";
        }
        return char.ToUpperInvariant(texto[0]) + texto[1..];
    }

    /// <summary>Guarda y, solo si se guardó, olvida el calendario recordado.</summary>
    private async Task<Result> GuardarAsync(CancellationToken ct, bool esFeriado = false)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                "Otro administrador cambió el calendario mientras lo editaba. Actualice e intente de nuevo.", ErrorType.Conflict);
        }
        catch (DbUpdateException ex) when (esFeriado && IndiceUnico.Choca(ex, "UX_DiasFeriados_Fecha"))
        {
            // El índice único de la fecha: otro administrador puso un feriado en esa fecha entretanto.
            // Otro fallo de la base sube tal cual, como en los demás servicios.
            return Result.Failure(FechaRepetida, ErrorType.Validation);
        }
        calendario.Invalidar();
        return Result.Success();
    }
}
