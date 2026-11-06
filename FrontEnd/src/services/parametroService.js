import api from "./api";

/** Tiempos de alertas y vencimientos de la custodia. Solo el superadministrador. */
export const parametroService = {
  listar: () => api.get("/parametros"),
  actualizar: (codigo, valor) => api.put(`/parametros/${encodeURIComponent(codigo)}`, { valor }),
};
