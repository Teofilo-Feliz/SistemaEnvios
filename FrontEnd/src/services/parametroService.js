import api from "./api";

/** Tiempos de alertas y vencimientos de la custodia. Solo el superadministrador. */
export const parametroService = {
  /** Los tiempos de la sección Alertas de custodia. */
  listar: () => api.get("/parametros"),
  /** Cuánto dura cada código QR, en minutos, en el orden del recorrido (sección Códigos QR). */
  listarCodigosQr: () => api.get("/parametros/codigos-qr"),
  /** Topes y mínimos de la operación (sección Límites de operación), en su orden. */
  listarLimites: () => api.get("/parametros/limites"),
  /** El sonido general de las notificaciones (sección Notificaciones): valor 1 encendido, 0 apagado. */
  listarNotificaciones: () => api.get("/parametros/notificaciones"),
  /** El plan del día obligatorio (sección Plan del día): valor 1 encendido, 0 apagado; vacía si falta el script. */
  listarPlanDiario: () => api.get("/parametros/plan-diario"),
  /** El mismo para todas las secciones; los de los códigos QR van en minutos y el sonido en 0 o 1. */
  actualizar: (codigo, valor) => api.put(`/parametros/${encodeURIComponent(codigo)}`, { valor }),
};
