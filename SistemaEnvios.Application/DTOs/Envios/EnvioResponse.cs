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
// Semáforo del tiempo objetivo de la etapa (diseño §5): "ATENCION", "ATRASADO" o null (a tiempo,
// etapa sin tiempos o estado final).
string? Semaforo = null,
// Horas enteras desde la última entrada al estado actual, laborales si el interruptor está
// encendido. Null en un estado final o si el historial no tiene esa entrada.
int? HorasEnEtapa = null);
