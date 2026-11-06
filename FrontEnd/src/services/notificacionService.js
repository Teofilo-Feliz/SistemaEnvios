import api from "./api";

export const notificacionService = {
  /** La campana: el servidor decide por el perfil qué avisos le tocan al usuario. */
  mias: (params = {}) => api.get("/notificaciones/mias", { params }),
  listTechnology: (params = {}) =>
    api.get("/notificaciones", { params: { rol: "TECNOLOGIA", ...params } }),
};
