import api from "./api";

/** Entrega del envío al chofer: la usa la filial (ida) y Transportación (vuelta). */
export const custodiaService = {
  entregarAChofer: (envioId, payload = {}) =>
    api.post(`/envios/${envioId}/entrega-chofer`, payload),
  /** Varios envíos (hasta 15) con el mismo chofer y un solo QR. Todo o nada. */
  entregarEnSalida: (payload) => api.post("/envios/salida-chofer", payload),
  /** Estado en vivo de cada envío de la salida, para la pantalla que muestra su QR. */
  estadoSalida: (token) => api.get(`/envios/salida-chofer/${token}`),
  /** Estado en vivo de la última entrega; null si el envío nunca se entregó a un chofer. */
  estadoEntrega: (envioId) => api.get(`/envios/${envioId}/entrega-chofer`),
  /** Solo Transportación: pasa a otro chofer un envío en camino. Registra la incidencia. */
  cambiarChoferEnRuta: (envioId, payload) => api.post(`/envios/${envioId}/cambio-chofer`, payload),
  /** Varios envíos pasan juntos al mismo chofer nuevo. Todo o nada. */
  cambiarChoferEnLote: (payload) => api.post("/envios/cambio-chofer", payload),
  /** Transportación registra un problema en el camino sin cambiar de chofer. */
  incidenciaEnRuta: (envioId, payload) =>
    api.post(`/envios/${envioId}/incidencia-en-ruta`, payload),
  /** Lo que va en camino con un chofer interno (vista "Envíos en ruta"). */
  enRuta: () => api.get("/custodia/en-ruta"),
  /** La incidencia en el camino se resolvió: sigue el mismo chofer. */
  continuarEnRuta: (envioId, payload) => api.post(`/envios/${envioId}/continuar-en-ruta`, payload),
  /** Transportación recibió en la sede lo que trae un chofer que no puede marcarlo él mismo. */
  entregaEnSede: (envioId, motivo) => api.post(`/envios/${envioId}/entrega-en-sede`, { motivo }),
  /** Transportación anula una entrega al chofer sin confirmar; en un cambio en ruta vuelve al anterior. */
  anularEntrega: (envioId, motivo) => api.post(`/envios/${envioId}/anular-entrega`, { motivo }),
  /** Transportación deshace un "entregué en la filial" marcado por error. */
  deshacerEntregaFilial: (envioId, motivo) =>
    api.post(`/envios/${envioId}/deshacer-entrega-filial`, { motivo }),
  /** Quien entrega declara que el chofer se llevó el envío sin confirmar (solo si escaneó). */
  declararRetiro: (envioId, motivo) => api.post(`/envios/${envioId}/retiro-declarado`, { motivo }),
  /** Transportación confirma en nombre del chofer (sin batería, sin datos, sin usuario). */
  confirmarManual: (envioId, motivo) =>
    api.post(`/envios/${envioId}/confirmacion-manual`, { motivo }),
  /** Alertas de custodia sin resolver, filtradas por el alcance del usuario. */
  alertas: () => api.get("/custodia/alertas"),
  /** Monitor de custodia: eventos paginados con filtros (desde, hasta, ubicacionId, choferInternoId, tipo, numeroEnvio). */
  eventos: (params) => api.get("/custodia/eventos", { params }),
  indicadores: () => api.get("/custodia/indicadores"),
  /** El CSV con los mismos filtros; responde un Blob. */
  exportar: (params) => api.get("/custodia/eventos/exportar", { params, responseType: "blob" }),
  /** Estados y eventos de custodia del envío, en orden. */
  lineaDeTiempo: (envioId) => api.get(`/envios/${envioId}/linea-de-tiempo`),
};
