import api from "./api";

/**
 * Transportación confirma lo que el chofer dice haber dejado en la sede: con el QR del chofer,
 * desde la bandeja o en nombre del chofer (con motivo). El backend decide qué le toca y quién
 * puede confirmar; aquí no se filtra nada.
 */
export const recepcionSedeService = {
  /**
   * { porConfirmar: [lote], enTransito: [envío] }. Un lote es { chofer, entregadoEn, vencido,
   * tieneCodigo, envios: [{ envioId, numeroEnvio, filial, entregadoEn, equipos }] }. Aquí token y
   * codigo llegan siempre nulos: el código lo muestra el chofer, no la bandeja.
   */
  pendientes: () => api.get("/transportacion/recepcion-sede/pendientes"),
  /** El lote del QR del chofer (con su token y código); si venció llega igual, con vencido = true. */
  loteToken: (token) => api.get(`/transportacion/recepcion-sede/lote/${encodeURIComponent(token)}`),
  /** El lote del código corto que muestra el chofer (sin distinguir mayúsculas). */
  loteCodigo: (codigo) =>
    api.get(`/transportacion/recepcion-sede/codigo/${encodeURIComponent(codigo)}`),
  /**
   * Confirma todo o nada. payload: { envios: [{ envioId, equipos: [{ envioEquipoId, resultado,
   * comentario }] }], via: "Qr" | "Bandeja" | "EnNombreDelChofer", token, motivo, latitud,
   * longitud }. Responde { recibidos: [numeroEnvio] }.
   */
  recibir: (payload) => api.post("/transportacion/recepcion-sede", payload),
};

/** Las tres vías de ViaRecepcionSedeEnum; el backend las serializa por nombre. */
export const VIAS_RECEPCION_SEDE = {
  qr: "Qr",
  bandeja: "Bandeja",
  enNombreDelChofer: "EnNombreDelChofer",
};
