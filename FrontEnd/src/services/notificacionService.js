import api from "./api";

export const notificacionService = {
  /** La campana: el servidor decide por el perfil qué avisos le tocan al usuario. */
  mias: (params = {}) => api.get("/notificaciones/mias", { params }),
  /** Chequeo rápido: una marca de lo último que llegó; si cambia, se pide la campana completa. */
  ultima: () => api.get("/notificaciones/ultima"),
  /** El usuario abrió el aviso: deja de salir en su campana (no en la de los demás). */
  marcarLeida: (id) => api.post(`/notificaciones/${id}/leida`),
  /**
   * "Marcar todas como leídas", hasta `hastaId` (el mayor id que mostraba la lista; sin él,
   * todas): devuelve { cantidad }.
   */
  marcarTodasLeidas: (hastaId) =>
    api.post("/notificaciones/leidas", null, { params: hastaId != null ? { hastaId } : {} }),
  listTechnology: (params = {}) =>
    api.get("/notificaciones", { params: { rol: "TECNOLOGIA", ...params } }),
};
