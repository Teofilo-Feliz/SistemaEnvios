import api from "./api";

/**
 * Módulo de Configuración. Solo el perfil Global escribe (lo verifica el backend); el estado de
 * GLPI lo lee cualquiera, para el aviso de "validación apagada".
 */
export const configuracionService = {
  glpi: () => api.get("/configuracion/glpi"),
  cambiarGlpi: (activo) => api.put("/configuracion/glpi", { activo }),
  ticketsSinValidar: (params) => api.get("/configuracion/glpi/tickets-sin-validar", { params }),
  revalidarTicket: (envioEquipoId) =>
    api.post(`/configuracion/glpi/tickets-sin-validar/${envioEquipoId}/validar`),
  revalidarTodos: () => api.post("/configuracion/glpi/tickets-sin-validar/validar"),
  corregirTicket: (envioEquipoId, numeroTicket) =>
    api.put(`/configuracion/glpi/tickets-sin-validar/${envioEquipoId}/ticket`, { numeroTicket }),

  transportePrivado: () => api.get("/configuracion/transporte-privado"),
  cambiarTransportePrivado: (activo) => api.put("/configuracion/transporte-privado", { activo }),

  /** Las reglas de la operación que necesitan las pantallas. Las lee cualquier usuario con sesión. */
  reglas: () => api.get("/configuracion/reglas"),

  historial: (params) => api.get("/configuracion/historial", { params }),

  tiposEquipo: (params) => api.get("/tipos-equipos", { params: { soloActivos: false, ...params } }),
  crearTipoEquipo: (nombre) => api.post("/tipos-equipos", { nombre }),
  renombrarTipoEquipo: (id, nombre) => api.put(`/tipos-equipos/${id}`, { nombre }),
  cambiarTipoEquipoActivo: (id, activo) => api.patch(`/tipos-equipos/${id}/activo`, { activo }),

  /**
   * Nombre vigente de cada estado, para las etiquetas (estadosStore). Lo lee cualquier usuario con
   * sesión, también el chofer y Trámite, que no tienen envios.consultar. Sin id: solo se usa por código.
   */
  nombresEstados: () => api.get("/estados-envio/nombres"),
  /** Nombre y descripción de un estado del envío (sección Nombres de los estados). */
  renombrarEstado: (estadoEnvioId, { nombre, descripcion }) =>
    api.put(`/estados-envio/${estadoEnvioId}/nombre`, { nombre, descripcion }),
  /**
   * Tiempo objetivo de una etapa (sección Tiempos por etapa), en horas. Van siempre los dos:
   * null quita ese aviso. Atrasado debe ser mayor que Atención (lo valida también el servidor).
   */
  cambiarTiemposEtapa: (estadoEnvioId, { horasAtencion, horasAtrasado }) =>
    api.put(`/estados-envio/${estadoEnvioId}/tiempos`, { horasAtencion, horasAtrasado }),

  tiposIncidencia: () => api.get("/tipos-incidencia", { params: { soloActivos: false } }),
  crearTipoIncidencia: (data) => api.post("/tipos-incidencia", data),
  renombrarTipoIncidencia: (codigo, nombre) =>
    api.put(`/tipos-incidencia/${encodeURIComponent(codigo)}`, { nombre }),
  cambiarTipoIncidenciaActivo: (codigo, activo) =>
    api.patch(`/tipos-incidencia/${encodeURIComponent(codigo)}/activo`, { activo }),
};

/** Aviso para que el banner de GLPI se actualice en cuanto el Global cambia el interruptor. */
export const EVENTO_GLPI_CAMBIADA = "configuracion-glpi-cambiada";
