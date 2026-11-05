import api from "./api";

/** Entrega del envío al chofer: la usa la filial (ida) y Transportación (vuelta). */
export const custodiaService = {
  entregarAChofer: (envioId, payload = {}) =>
    api.post(`/envios/${envioId}/entrega-chofer`, payload),
  /** Estado en vivo de la última entrega; null si el envío nunca se entregó a un chofer. */
  estadoEntrega: (envioId) => api.get(`/envios/${envioId}/entrega-chofer`),
  /** Solo Transportación: pasa a otro chofer un envío en camino. Registra la incidencia. */
  cambiarChoferEnRuta: (envioId, payload) => api.post(`/envios/${envioId}/cambio-chofer`, payload),
  /** La incidencia en el camino se resolvió: sigue el mismo chofer. */
  continuarEnRuta: (envioId, payload) => api.post(`/envios/${envioId}/continuar-en-ruta`, payload),
};
