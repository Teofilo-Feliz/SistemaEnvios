import api from "./api";

/**
 * Lo que usa el chofer desde su flota. El backend decide sobre qué entregas puede actuar
 * comparando su usuario con el chofer de cada asignación: aquí no se filtra nada.
 */
export const choferService = {
  misEnvios: () => api.get("/chofer/envios"),
  /** Lo terminado en un día (aaaa-mm-dd, hora local). */
  historial: (fecha) => api.get("/chofer/historial", { params: fecha ? { fecha } : {} }),
  // desde: "lista" cuando se abre desde "Mis envíos": no cuenta como escaneo del QR.
  abrirEntrega: (token, desde) =>
    api.get(`/chofer/entregas/${token}`, { params: desde ? { desde } : {} }),
  /** El QR de una salida: varios envíos entregados juntos. Cada uno se confirma con su token. */
  abrirSalida: (token, desde) =>
    api.get(`/chofer/salidas/${token}`, { params: desde ? { desde } : {} }),
  confirmar: (token, payload) => api.post(`/chofer/entregas/${token}/confirmacion`, payload),
  rechazar: (token, payload) => api.post(`/chofer/entregas/${token}/rechazo`, payload),
  /** Llegó a la sede: entrega en Transportación, de un toque, lo que trae hacia Tecnología. */
  entregarEnTransportacion: (payload) => api.post("/chofer/entregas-transportacion", payload),
  /**
   * Otro QR y código para una entrega en la sede que Transportación aún no confirma. Si el
   * vigente no ha vencido, el backend devuelve ese mismo.
   */
  renovarEntregaSede: (token) => api.post(`/chofer/entregas-sede/${token}/renovar`),
  /** Lo dejó en la filial; la filial todavía tiene que verificar los equipos. */
  entregarEnFilial: (envioId, payload) =>
    api.post(`/chofer/envios/${envioId}/entrega-filial`, payload),
  /** Los equipos de un envío que lleva, para indicar cuáles faltan o se dañaron. */
  equiposDeEnvio: (envioId) => api.get(`/chofer/envios/${envioId}/equipos`),
  /** Avisa de un problema en el camino; Transportación decide qué hacer. */
  reportarIncidencia: (envioId, payload) =>
    api.post(`/chofer/envios/${envioId}/incidencias`, payload),
  /** Reconoce que tiene el envío que quien entregó declaró que se llevó sin confirmar. */
  reconocerRetiro: (envioId) => api.post(`/chofer/envios/${envioId}/reconocer-retiro`),
};

/** La URL que va dentro del QR. El token es aleatorio: no revela el envío. */
export function urlDeEntrega(token) {
  return `${window.location.origin}/chofer/entrega/${token}`;
}

/** La URL del QR de una salida (varios envíos con el mismo chofer). */
export function urlDeSalida(token) {
  return `${window.location.origin}/chofer/salida/${token}`;
}

/**
 * La URL del QR que el chofer muestra al dejar envíos en la sede. La escanea Transportación con
 * su propio teléfono y confirma con su sesión.
 */
export function urlDeRecepcionSede(token) {
  return `${window.location.origin}/transportacion/recibir?token=${encodeURIComponent(token)}`;
}

const RUTA_QR =
  /^\/chofer\/(entrega|salida)\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$/i;

/**
 * La ruta de un QR leído (entrega de un envío o salida de varios), solo si es de este mismo
 * LogiTrack. Cualquier otro contenido (otra web, texto suelto) devuelve null: el escáner no
 * navega a lugares ajenos.
 */
export function rutaDeQr(texto) {
  try {
    const url = new URL(String(texto).trim());
    if (url.origin !== window.location.origin) return null;
    const partes = url.pathname.match(RUTA_QR);
    return partes ? `/chofer/${partes[1].toLowerCase()}/${partes[2]}` : null;
  } catch {
    return null;
  }
}
