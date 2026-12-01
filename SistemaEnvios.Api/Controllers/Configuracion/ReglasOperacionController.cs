using Microsoft.AspNetCore.Mvc;
using SistemaEnvios.Api.Security;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;

namespace SistemaEnvios.Api.Controllers.Configuracion;

/// <summary>
/// Las reglas de la operación que la interfaz necesita conocer: largo mínimo de los motivos,
/// máximos por salida y por asignación, y si el sonido de las notificaciones está encendido. Se
/// cambian en Configuración (solo el superadministrador, con api/parametros); aquí solo se leen.
/// </summary>
[ApiController]
[Route("api/configuracion/reglas")]
public sealed class ReglasOperacionController(IReglasOperacion reglas) : ControllerBase
{
    /// <summary>
    /// Sin permiso concreto: todo usuario autenticado escribe motivos o recibe notificaciones
    /// (el chofer y Trámite y Archivo no tienen envios.consultar), y el frontend las carga al
    /// iniciar. Son valores de operación, no datos de nadie. La FallbackPolicy sigue exigiendo que
    /// esté autenticado.
    /// </summary>
    [HttpGet]
    [AutenticacionSuficiente]
    public async Task<IActionResult> Obtener(CancellationToken ct) => Ok(await reglas.ObtenerAsync(ct));
}
