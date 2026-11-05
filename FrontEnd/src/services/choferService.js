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
  confirmar: (token, payload) => api.post(`/chofer/entregas/${token}/confirmacion`, payload),
  rechazar: (token, payload) => api.post(`/chofer/entregas/${token}/rechazo`, payload),
  /** Llegó a la sede: entrega en Transportación, de un toque, lo que trae hacia Tecnología. */
  entregarEnTransportacion: (payload) => api.post("/chofer/entregas-transportacion", payload),
  /** Lo dejó en la filial; la filial todavía tiene que verificar los equipos. */
  entregarEnFilial: (envioId, payload) =>
    api.post(`/chofer/envios/${envioId}/entrega-filial`, payload),
};

/** La URL que va dentro del QR. El token es aleatorio: no revela el envío. */
export function urlDeEntrega(token) {
  return `${window.location.origin}/chofer/entrega/${token}`;
}

const RUTA_ENTREGA =
  /^\/chofer\/entrega\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$/i;

/**
 * El token de un QR leído, solo si es una entrega de este mismo LogiTrack. Cualquier otro
 * contenido (otra web, texto suelto) devuelve null: el escáner no navega a lugares ajenos.
 */
export function tokenDeQr(texto) {
  try {
    const url = new URL(String(texto).trim());
    if (url.origin !== window.location.origin) return null;
    return url.pathname.match(RUTA_ENTREGA)?.[1] ?? null;
  } catch {
    return null;
  }
}
