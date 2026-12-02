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
  ANULACION_ENTREGA: "Entrega anulada por Transportación",
  ENTREGA_DESHECHA: "Entrega en filial deshecha",
  CONTINUA_EN_RUTA: "Sigue con el mismo chofer",
  // Trámite y Archivo: el tramo de Transportación a Tecnología.
  RECOGIDA_TRAMITE: "Recogido por Trámite y Archivo",
  FALTANTE_EN_RECOGIDA: "Faltante al recoger",
  ENTREGA_TECNOLOGIA_TRAMITE: "Entregado en Tecnología por Trámite",
  RECEPCION_SIN_TRAMITE: "Recibido sin pasar por Trámite",
  ALERTA_SIN_RECOGER: "Alerta: sin recoger en Transportación",
  ALERTA_TRASLADO_DEMORADO: "Alerta: traslado a Tecnología demorado",
  // Transportación confirma lo que el chofer dejó en la sede.
  RECEPCION_TRANSPORTACION: "Recibido por Transportación",
  ALERTA_SEDE_SIN_CONFIRMAR: "Entrega sin confirmar en la sede",
  // Tecnología confirma lo que Trámite y Archivo le entregó.
  RECEPCION_TECNOLOGIA_TRAMITE: "Recibido por Tecnología (de Trámite)",
  ALERTA_TECNOLOGIA_SIN_CONFIRMAR: "Entrega en Tecnología sin confirmar",
  // Quien no recogió ni entregó el lote (el superadministrador) vio su código: no puede confirmarlo.
  CODIGO_REGENERADO: "Código de entrega mostrado por el superadministrador",
  // QR de un solo uso: quien escanea primero toma el lote; renovar con liberar lo suelta.
  ESCANEO_SEDE: "Escaneado en la sede",
  ESCANEO_TECNOLOGIA: "Escaneado en Tecnología",
  // La filial confirma lo que el chofer le dejó (QR de un solo uso, como en la sede).
  ESCANEO_FILIAL: "Escaneado en la filial",
  RECEPCION_FILIAL: "Recibido por la filial",
  ESCANEO_LIBERADO: "Código liberado",
};

// Trámite: el faltante pesa como un retiro; el recibo sin Trámite y sus alertas, como las demás
// alertas; la entrega en Tecnología, como la entrega en destino. La recogida queda neutra, igual
// que la entrega al chofer.
const ROJOS = [
  "ESCANEO_NO_AUTORIZADO",
  "QR_VENCIDO",
  "RETIRO_DECLARADO",
  "RECHAZO",
  "FALTANTE_EN_RECOGIDA",
];
const AMBAR = [
  "ALERTA_ESCANEO_SIN_CONFIRMAR",
  "ALERTA_RECEPCION_PENDIENTE",
  "INCIDENCIA_EN_RUTA",
  "RECEPCION_SIN_TRAMITE",
  "ALERTA_SIN_RECOGER",
  "ALERTA_TRASLADO_DEMORADO",
  "ALERTA_SEDE_SIN_CONFIRMAR",
  "ALERTA_TECNOLOGIA_SIN_CONFIRMAR",
  "CODIGO_REGENERADO",
  // Liberar suelta un lote ya tomado: se mira como el código mostrado por el superadministrador.
  "ESCANEO_LIBERADO",
];
const VERDES = [
  "CONFIRMACION",
  "CONFIRMACION_MANUAL",
  "ENTREGA_EN_DESTINO",
  "TRANSBORDO",
  "ENTREGA_TECNOLOGIA_TRAMITE",
  "RECEPCION_TRANSPORTACION",
  "RECEPCION_TECNOLOGIA_TRAMITE",
  "RECEPCION_FILIAL",
];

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
