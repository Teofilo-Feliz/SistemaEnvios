import api from "./api";

/**
 * Catálogo de parentescos del transporte privado. Los activos los lee cualquier usuario (la
 * pantalla del envío los ofrece); la lista completa y los cambios son del perfil Global, en la
 * sección Parentescos de Configuración (lo verifica el backend).
 */
export const parentescoService = {
  activos: () => api.get("/parentescos", { params: { activos: true } }),
  listar: () => api.get("/configuracion/parentescos"),
  crear: (nombre) => api.post("/configuracion/parentescos", { nombre }),
  renombrar: (id, nombre) => api.put(`/configuracion/parentescos/${id}`, { nombre }),
  cambiarActivo: (id, activo) => api.put(`/configuracion/parentescos/${id}/activo`, { activo }),
};
