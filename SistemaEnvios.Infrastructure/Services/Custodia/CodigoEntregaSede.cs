using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// El código corto del lote que el chofer entregó en la sede: lo que Transportación escribe si la
/// cámara no lee el QR. Seis caracteres sin los que se confunden al leerlos en voz alta o en
/// pantalla (0/O, 1/I/L).
/// </summary>
public static class CodigoEntregaSede
{
    public const string Alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int Largo = 6;

    /// <summary>
    /// Intentos antes de rendirse: con 31^6 combinaciones y pocos lotes vivos a la vez, chocar
    /// tantas veces seguidas solo puede ser una falla, no mala suerte.
    /// </summary>
    private const int Intentos = 20;

    /// <summary>Un código al azar (generador criptográfico: no se puede adivinar el siguiente).</summary>
    public static string Nuevo() => RandomNumberGenerator.GetString(Alfabeto, Largo);

    /// <summary>
    /// Un código que no usa ninguna asignación activa: es lo que Transportación busca, así que dos
    /// lotes vivos no pueden compartirlo. Los de asignaciones ya cerradas se pueden repetir.
    /// </summary>
    /// <param name="generador">Solo para pruebas; por omisión, <see cref="Nuevo"/>.</param>
    public static async Task<string> NuevoUnicoAsync(
        SistemaEnviosDbContext db, CancellationToken ct, Func<string>? generador = null)
    {
        generador ??= Nuevo;
        for (var intento = 0; intento < Intentos; intento++)
        {
            var codigo = generador();
            var usado = await db.AsignacionesChofer.AnyAsync(x => x.Activa && x.CodigoEntregaSede == codigo, ct);
            if (!usado) return codigo;
        }
        throw new InvalidOperationException("No fue posible generar un código de entrega libre.");
    }
}
