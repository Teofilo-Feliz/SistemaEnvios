namespace SistemaEnvios.Application.DTOs.Envios;

using SistemaEnvios.Domain.Enums;

public sealed record EnvioResponse(
int EnvioId,
string NumeroEnvio,
int UbicacionOrigenId,
int UbicacionDestinoId,
int EstadoEnvioId,
DireccionEnvioEnum Direccion,
Guid UsuarioSolicitanteId,
string? Observaciones,
int? TipoTransporteId,
EstrategiaTransporteEnum? EstrategiaTransporte,
string? NombreTipoTransporte,
// True si el envío está de vuelta donde estaba antes de entregarse al chofer porque su última
// entrega fue rechazada. Deja de serlo en cuanto se vuelve a entregar.
bool DevueltoPorChofer = false,
// True mientras un chofer tiene el envío a su cargo (entrega activa en la custodia por chofer):
// solo él lo da por entregado, nadie registra la llegada en su nombre.
bool ChoferACargo = false,
// Quien de Trámite y Archivo tiene el envío (su traslado activo) mientras está en
// RECIBIDO_TRAMITE_ARCHIVO o ENTREGADO_TECNOLOGIA. Solo lo llena el detalle; la lista no lo trae.
string? ResponsableTramite = null,
// True si sigue en RECIBIDO_TRANSPORTACION y Trámite y Archivo lo reportó sin ninguno de sus
// equipos (todos "Falta"): no lo recogerá, le toca a Tecnología recibirlo por respaldo.
bool SinEquiposParaRecoger = false);
