/**
 * Los tipos de evento de custodia en palabras (los mismos de TiposEventoCustodia.Titulos en el
 * backend) y el color con que se pintan: rojo lo que hay que mirar, ámbar las alertas, verde lo
 * que salió bien.
 */
export const EVENTOS_CUSTODIA = {
  ENTREGA_A_CHOFER: "Entregado al chofer",
  ESCANEO: "Escaneó el QR",
  ESCANEO_NO_AUTORIZADO: "Intento de escaneo no autorizado",
  CONFIRMACION: "Chofer confirmó los equipos",
  CONFIRMACION_MANUAL: "Confirmación manual",
  RECHAZO: "Chofer rechazó la entrega",
  RETIRO_DECLARADO: "Retiro declarado",
  ALERTA_ESCANEO_SIN_CONFIRMAR: "Alerta: escaneado sin confirmar",
  QR_VENCIDO: "QR vencido sin escanear",
  ENTREGA_EN_DESTINO: "Entregado en destino",
  ALERTA_RECEPCION_PENDIENTE: "Alerta: recepción pendiente",
  INCIDENCIA_EN_RUTA: "Problema en el camino",
  TRANSBORDO: "Cambio de chofer",
};

const ROJOS = ["ESCANEO_NO_AUTORIZADO", "QR_VENCIDO", "RETIRO_DECLARADO", "RECHAZO"];
const AMBAR = ["ALERTA_ESCANEO_SIN_CONFIRMAR", "ALERTA_RECEPCION_PENDIENTE", "INCIDENCIA_EN_RUTA"];
const VERDES = ["CONFIRMACION", "CONFIRMACION_MANUAL", "ENTREGA_EN_DESTINO", "TRANSBORDO"];

/** "rojo", "ambar", "verde" o "neutro". */
export function colorEvento(tipo) {
  if (ROJOS.includes(tipo)) return "rojo";
  if (AMBAR.includes(tipo)) return "ambar";
  if (VERDES.includes(tipo)) return "verde";
  return "neutro";
}

export const nombreEvento = (tipo) => EVENTOS_CUSTODIA[tipo] || tipo;

/** Enlace a Google Maps, o null si el evento no trae ubicación. */
export const enlaceMapa = (x) =>
  x.latitud != null && x.longitud != null
    ? `https://www.google.com/maps?q=${x.latitud},${x.longitud}`
    : null;
