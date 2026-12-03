import api from "./api";

// Vehículos de la institución (pantalla Transporte). Todo pide 'transportes.administrar'.
export const vehiculoService = {
  listar: (params) => api.get("/vehiculos", { params }),
  activos: () => api.get("/vehiculos/activos"),
  crear: (d) => api.post("/vehiculos", d),
  actualizar: (id, d) => api.put(`/vehiculos/${id}`, d),
  cambiarActivo: (id, activo) => api.patch(`/vehiculos/${id}/activo`, { activo }),
};
