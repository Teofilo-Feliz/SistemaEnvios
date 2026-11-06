import api from "./api";

export const transporteService = {
  /** "Recepción del chofer": entregado a un chofer que todavía no confirma con el QR. */
  pendingCustody: (params) => api.get("/transportes/pendientes-custodia", { params }),
  getByEnvio: (envioId) => api.get(`/transportes/por-envio/${envioId}`),
  create: (payload) => api.post("/transportes", payload),
  update: (id, payload) => api.put(`/transportes/${id}`, payload),
};
