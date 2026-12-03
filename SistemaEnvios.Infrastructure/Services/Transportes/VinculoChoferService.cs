using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Transportes;

/// <summary>
/// Regla única del vínculo chofer–usuario por código de empleado. La usan el inicio de sesión del
/// chofer y el alta/edición del chofer en Transportación.
/// </summary>
/// <remarks>
/// Se vincula el usuario U al chofer C solo si C está activo y sin usuario, U es chofer, está activo,
/// tiene el mismo código (normalizado) y no maneja ya a otro chofer. Si dos peticiones compiten, la
/// restricción única de <c>ChoferesInternos.UsuarioId</c> decide; la que pierde no falla.
/// </remarks>
public sealed class VinculoChoferService(
    SistemaEnviosDbContext db, IUnitOfWork uow, IUserContext usuario, TimeProvider reloj, ILogger<VinculoChoferService> log)
    : IVinculoChoferService
{
    /// <summary>Largo de <c>UsuariosReferencia.NumeroEmpleado</c> en la base.</summary>
    private const int LargoCodigo = 30;

    public async Task RegistrarUsuarioActualAsync(CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId) return;

        var codigo = CodigoEmpleado.Normalizar(usuario.EmployeeCode);
        if (codigo is { Length: > LargoCodigo })
        {
            // Recortarlo podría vincularlo con otra persona: se registra sin código y se avisa.
            log.LogWarning("El código de empleado del usuario {UsuarioId} tiene {Largo} caracteres (máximo {Maximo}); se registra sin código y sin vínculo.",
                usuarioId, codigo.Length, LargoCodigo);
            codigo = null;
        }
        var nombre = Recortar(usuario.Name ?? usuario.Email ?? "Chofer sin nombre", 150);
        var correo = usuario.Email is null ? null : Recortar(usuario.Email, 254);
        var posicion = string.IsNullOrWhiteSpace(usuario.Position) ? null : Recortar(usuario.Position.Trim(), 150);
        var ahora = Ahora();

        var registro = await db.UsuariosReferencia.FirstOrDefaultAsync(x => x.UsuarioExternoId == usuarioId, ct);
        if (registro is null)
        {
            registro = new UsuarioReferencia { UsuarioExternoId = usuarioId, NombreCompleto = nombre, Origen = "AUTHMANAGER" };
            db.UsuariosReferencia.Add(registro);
        }

        if (registro.NumeroEmpleado != codigo && codigo is not null)
        {
            // El código es único en el AD: si otro registro lo tiene, ese es el desactualizado.
            var viejos = await db.UsuariosReferencia
                .Where(x => x.NumeroEmpleado == codigo && x.UsuarioExternoId != usuarioId)
                .ToListAsync(ct);
            foreach (var viejo in viejos) viejo.NumeroEmpleado = null;
        }

        var cambio = db.Entry(registro).State == EntityState.Added
            || registro.NombreCompleto != nombre || registro.Correo != correo || registro.Posicion != posicion
            || registro.NumeroEmpleado != codigo || !registro.EsChofer || !registro.Activo || registro.Origen != "AUTHMANAGER";
        if (cambio)
        {
            registro.NombreCompleto = nombre;
            registro.Correo = correo;
            registro.Posicion = posicion;
            registro.NumeroEmpleado = codigo;
            registro.EsChofer = true;
            registro.Activo = true;
            registro.Origen = "AUTHMANAGER";
            registro.FechaUltimaSincronizacion = ahora;
        }

        if (codigo is not null && !await db.ChoferesInternos.AnyAsync(x => x.UsuarioId == usuarioId, ct))
        {
            var chofer = await db.ChoferesInternos
                .FirstOrDefaultAsync(x => x.NumeroEmpleado == codigo && x.Activo && x.UsuarioId == null, ct);
            // En el inicio de sesión, quien modifica es el propio chofer.
            if (chofer is not null) Vincular(chofer, usuarioId, usuarioId);
        }

        if (!db.ChangeTracker.HasChanges()) return;
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Lo normal es una carrera: dos pantallas del mismo usuario entrando a la vez, y la otra
            // ya lo registró o vinculó. Se deja en el log por si es un rechazo que se repite.
            log.LogWarning(ex, "No se pudo guardar el registro o el vínculo de chofer del usuario {UsuarioId}.", usuarioId);
            db.ChangeTracker.Clear();
        }
    }

    public async Task<UsuarioReferencia?> CandidatoAsync(ChoferInterno chofer, CancellationToken ct = default)
    {
        var codigo = CodigoEmpleado.Normalizar(chofer.NumeroEmpleado);
        if (codigo is null) return null;
        var choferId = chofer.ChoferInternoId;
        return await db.UsuariosReferencia.AsNoTracking()
            .Where(u => u.EsChofer && u.Activo && u.NumeroEmpleado == codigo)
            .Where(u => !db.ChoferesInternos.Any(c => c.UsuarioId == u.UsuarioExternoId && c.ChoferInternoId != choferId))
            .OrderBy(u => u.UsuarioExternoId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<UsuarioReferencia?> IntentarVincularAsync(ChoferInterno chofer, Guid modificadoPor, CancellationToken ct = default)
    {
        if (!chofer.Activo || chofer.UsuarioId is not null) return null;
        var candidato = await CandidatoAsync(chofer, ct);
        if (candidato is null) return null;
        Vincular(chofer, candidato.UsuarioExternoId, modificadoPor);
        return candidato;
    }

    private void Vincular(ChoferInterno chofer, Guid usuarioId, Guid modificadoPor)
    {
        chofer.UsuarioId = usuarioId;
        chofer.FechaModificacion = Ahora();
        chofer.UsuarioModificacionId = modificadoPor;
    }

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    private static string Recortar(string valor, int largo) => valor.Length <= largo ? valor : valor[..largo];
}
