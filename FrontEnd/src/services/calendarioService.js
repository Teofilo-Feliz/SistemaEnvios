import api from "./api";

/**
 * Sección Días laborables de Configuración: días de la semana, interruptor de tiempo laboral y
 * feriados. Leer y cambiar es solo del perfil Global (lo verifica el backend).
 *
 * Los días van como máscara: bit 0 = lunes … bit 6 = domingo (lunes a sábado = 63).
 */
export const calendarioService = {
  obtener: () => api.get("/configuracion/calendario"),
  cambiarDias: (diasLaborables) => api.put("/configuracion/calendario/dias", { diasLaborables }),
  cambiarModo: (activo) => api.put("/configuracion/calendario/modo", { activo }),
  agregarFeriado: (fecha, nombre) =>
    api.post("/configuracion/calendario/feriados", { fecha, nombre }),
  actualizarFeriado: (id, fecha, nombre) =>
    api.put(`/configuracion/calendario/feriados/${id}`, { fecha, nombre }),
  quitarFeriado: (id) => api.delete(`/configuracion/calendario/feriados/${id}`),
};
