using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Si un guardado falló por un índice único (dos administradores pusieron el mismo valor a la vez).
/// Solo eso se traduce a "ya existe"; cualquier otro fallo (una FK, un corte de la base) se deja
/// subir como en el resto de los servicios, para no disfrazarlo de un nombre repetido.
/// </summary>
internal static class IndiceUnico
{
    /// <param name="indice">El nombre del índice único (p. ej. UX_Parentescos_Nombre).</param>
    public static bool Choca(DbUpdateException ex, string indice) =>
        (ex.InnerException as SqlException)?.Number is 2601 or 2627
        || (ex.InnerException?.Message ?? ex.Message).Contains(indice, StringComparison.OrdinalIgnoreCase);
}
