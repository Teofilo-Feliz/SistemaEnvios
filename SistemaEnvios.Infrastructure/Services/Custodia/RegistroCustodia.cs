using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Anota un evento de custodia. No guarda: el evento viaja en la misma transacción que el
/// cambio que describe, salvo los que deben quedar aunque la operación falle (un intento no
/// autorizado), que guarda quien llama por separado.
/// </summary>
public sealed class RegistroCustodia(SistemaEnviosDbContext db)
{
    private const int LargoDispositivo = 300;
    private const int LargoIp = 45;

    public EventoCustodia Registrar(
        int envioId, string tipo, Guid? usuarioId, DateTime fecha,
        int? asignacionId = null, int? choferId = null,
        DatosDispositivo? dispositivo = null, string? observaciones = null)
    {
        var evento = new EventoCustodia
        {
            EnvioId = envioId,
            AsignacionChoferId = asignacionId,
            Tipo = tipo,
            UsuarioId = usuarioId,
            ChoferInternoId = choferId,
            Fecha = fecha,
            Ip = Recortar(dispositivo?.Ip, LargoIp),
            Dispositivo = Recortar(dispositivo?.Dispositivo, LargoDispositivo),
            Latitud = dispositivo?.Latitud,
            Longitud = dispositivo?.Longitud,
            Observaciones = Recortar(observaciones, 2000)
        };
        db.EventosCustodia.Add(evento);
        return evento;
    }

    private static string? Recortar(string? valor, int largo) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Length <= largo ? valor : valor[..largo];
}
