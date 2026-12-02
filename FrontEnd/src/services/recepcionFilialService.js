import api from "./api";

/**
 * La filial de destino confirma lo que el chofer dice haberle dejado: con el QR de su teléfono, con
 * su código corto o, sin ellos, indicando el motivo. El backend decide qué le toca y quién puede
 * confirmar (perfil Filial de esa filial, o Global); aquí no se filtra nada.
 */
export const recepcionFilialService = {
  /**
   * { porConfirmar: [lote], enTransito: [envío] }. Un lote es { chofer, filial, entregadoEn,
   * vencido, tieneCodigo, escaneadoPor, fechaEscaneo, envios }; un envío es { envioId, numeroEnvio,
   * chofer, entregadoEn, equiposFaltantes, equipos: [{ envioEquipoId, tipoEquipo, serial,
   * etiqueta }] }. Aquí token y codigo llegan siempre nulos (tieneCodigo dice si hay): el código
   * lo muestra el chofer, no la bandeja. enTransito es lo que sigue en camino hacia la filial (el
   * chofer no marcó la entrega): se recibe sin código, con motivo.
   */
  pendientes: () => api.get("/filial/recepcion-chofer/pendientes"),
  /** El lote del QR del chofer (con su token y código); si venció llega igual, con vencido = true. */
  loteToken: (token) => api.get(`/filial/recepcion-chofer/lote/${encodeURIComponent(token)}`),
  /** El lote del código corto que muestra el chofer (sin distinguir mayúsculas). Trae su token. */
  loteCodigo: (codigo) => api.get(`/filial/recepcion-chofer/codigo/${encodeURIComponent(codigo)}`),
  /**
   * Confirma todo o nada. payload: { envios: [{ envioId, equipos: [{ envioEquipoId, resultado,
   * comentario }] }], via: "Qr" | "Codigo" | "SinQr", token (el del lote, con Qr y con Codigo),
   * motivo, latitud, longitud }. Responde { recibidos: [numeroEnvio] }.
   */
  recibir: (payload) => api.post("/filial/recepcion-chofer", payload),
  /**
   * El superadministrador suelta el lote tomado al que pertenece el envío (por envío porque la
   * bandeja no trae el token): quien lo tomó deja de poder confirmar y el QR vuelve a servir.
   */
  liberarPorEnvio: (envioId) =>
    api.post(`/filial/recepcion-chofer/envio/${encodeURIComponent(envioId)}/liberar`),
};

/** Las tres vías de ViaRecepcionFilialEnum; el backend las serializa por nombre. */
export const VIAS_RECEPCION_FILIAL = { qr: "Qr", codigo: "Codigo", sinQr: "SinQr" };
