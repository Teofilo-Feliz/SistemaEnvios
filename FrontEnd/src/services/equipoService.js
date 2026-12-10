import api from "./api";

export const equipoService = {
  // Paginado y filtrado en el servidor: el inventario son 34 filiales por todos sus equipos.
  list: (params) => api.get("/equipos", { params }),
  get: (id) => api.get(`/equipos/${id}`),
  // Por dónde ha pasado el equipo. Paginado: un equipo viejo acumula viajes.
  history: (id, params) => api.get(`/equipos/${id}/historial`, { params }),
  // Un viaje del historial con todo lo que le pasó al equipo en él (la ventana de la ficha).
  viaje: (id, envioId) => api.get(`/equipos/${id}/viajes/${envioId}`),
  create: (payload) => api.post("/equipos", payload),
  update: (id, payload) => api.put(`/equipos/${id}`, payload),

  // Inventario: solo Tecnología. Asignar crea el envío a la filial y lo devuelve
  // ({ envioId, numeroEnvio, ... }); payload = { filialId, motivo, equipos: [{ equipoId, numeroTicket }] }.
  asignar: (payload) => api.post("/equipos/asignar", payload),
  // payload = { motivo, detalle }. Los dos responden 204.
  quitarDeFilial: (id, payload) => api.post(`/equipos/${id}/quitar-de-filial`, payload),
  darDeBaja: (id, payload) => api.post(`/equipos/${id}/dar-de-baja`, payload),
  // Historial de inventario del equipo (alta, asignaciones, quitar de la filial, descarte). Paginado.
  asignaciones: (id, params) => api.get(`/equipos/${id}/asignaciones`, { params }),

  // Si el código de activo está libre en toda la base. No sirve mirar el inventario que el
  // formulario ya tiene: ese solo trae los equipos del origen, y el código puede ser de otra filial.
  codigoActivoDisponible: (codigo, params = {}) =>
    api.get(`/equipos/codigo-activo-disponible/${encodeURIComponent(codigo)}`, { params }),
};
