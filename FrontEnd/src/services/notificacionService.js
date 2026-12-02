import api from "./api";

export const notificacionService = {
  /** La campana: el servidor decide por el perfil qué avisos le tocan al usuario. */
  mias: (params = {}) => api.get("/notificaciones/mias", { params }),
  /** Chequeo rápido: una marca de lo último que llegó; si cambia, se pide la campana completa. */
  ultima: () => api.get("/notificaciones/ultima"),
  listTechnology: (params = {}) =>
    api.get("/notificaciones", { params: { rol: "TECNOLOGIA", ...params } }),
};
