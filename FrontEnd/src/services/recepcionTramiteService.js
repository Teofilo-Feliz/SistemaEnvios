import api from "./api";

/**
 * Soporte técnico confirma lo que Trámite y Archivo dice haber dejado en Tecnología: con el QR del
 * teléfono de Trámite, con su código corto o desde la PC sin código (con motivo). El backend decide
 * qué se puede recibir y quién puede confirmar; aquí no se filtra nada.
 */
export const recepcionTramiteService = {
  /**
   * { porConfirmar: [lote], sinDeclarar: [envío] }. Un lote es { token, codigo, entregadoPor,
   * entregadoEn, vencido, envios }; un envío es { envioId, numeroEnvio, filial, entregadoPor,
   * entregadoEn, equiposFaltantes, equipos: [{ envioEquipoId, tipoEquipo, serial, etiqueta,
   * problemaConocido, problemaConocidoTipo: "DANO" | "INCOMPLETO" | null }] }.
   */
  pendientes: () => api.get("/tecnologia/recepcion-tramite/pendientes"),
  /** El lote del QR de Trámite; si venció llega igual, con vencido = true. */
  loteToken: (token) => api.get(`/tecnologia/recepcion-tramite/lote/${encodeURIComponent(token)}`),
  /** El lote del código corto que muestra Trámite (sin distinguir mayúsculas). */
  loteCodigo: (codigo) =>
    api.get(`/tecnologia/recepcion-tramite/codigo/${encodeURIComponent(codigo)}`),
  /**
   * Confirma todo o nada. payload: { envios: [{ envioId, equipos: [{ envioEquipoId, resultado,
   * comentario }] }], via: "Qr" | "Codigo" | "SinQr", token, codigo, motivo, latitud, longitud }.
   * Responde { recibidos: [numeroEnvio] }.
   */
  recibir: (payload) => api.post("/tecnologia/recepcion-tramite", payload),
};

/** Las tres vías de ViaRecepcionTramiteEnum; el backend las serializa por nombre. */
export const VIAS_RECEPCION_TRAMITE = { qr: "Qr", codigo: "Codigo", sinQr: "SinQr" };
