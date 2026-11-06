using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Configuracion;

/// <summary>
/// Deja constancia de un cambio de Configuración. No guarda: entra en el mismo SaveChanges que el
/// cambio, para que ningún cambio quede sin su registro ni un registro sin su cambio.
/// </summary>
internal static class RegistroConfiguracion
{
    public static void Registrar(
        SistemaEnviosDbContext db, string seccion, string elemento, string? anterior, string? nuevo,
        Guid usuarioId, DateTime fecha) =>
        db.CambiosConfiguracion.Add(new CambioConfiguracion
        {
            Seccion = seccion,
            Elemento = Recortar(elemento, 200)!,
            ValorAnterior = Recortar(anterior, 300),
            ValorNuevo = Recortar(nuevo, 300),
            UsuarioId = usuarioId,
            Fecha = fecha
        });

    public static string Activo(bool activo) => activo ? "Activo" : "Inactivo";

    private static string? Recortar(string? texto, int maximo) =>
        texto is null || texto.Length <= maximo ? texto : texto[..(maximo - 3)] + "...";
}
