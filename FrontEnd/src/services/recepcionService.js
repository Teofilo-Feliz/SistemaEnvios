import api from "./api";
export const recepcionService = {
  // payload: { envioId, motivoSinTramite? }. El motivo es obligatorio (3–500) solo cuando
  // Tecnología recibe un institucional que Trámite y Archivo no recogió (RECIBIDO_TRANSPORTACION).
  create: (payload) => api.post("/recepciones", payload),
  verify: (id, payload) =>
    api.post(`/recepciones/${id}/equipos/verificacion`, { recepcionId: id, ...payload }),
  complete: (id) => api.post(`/recepciones/${id}/finalizacion`),
  // Varios envíos a la vez, todos conformes. Devuelve { recibidos, omitidos: [{ envioId, numeroEnvio, motivo }] }.
  receiveBatch: (envioIds) => api.post("/recepciones/lote", { envioIds }),
};
