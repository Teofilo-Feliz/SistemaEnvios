import api from "./api";

// Plan del día de los choferes (vehículo + ruta). Las fechas van como aaaa-mm-dd, día de RD.
export const planDiaService = {
  obtener: (fecha) => api.get("/plan-dia", { params: { fecha } }),
  guardarFila: (fecha, choferId, datos) =>
    api.put(`/plan-dia/${fecha}/choferes/${choferId}`, datos),
  copiarAyer: (fecha) => api.post(`/plan-dia/${fecha}/copiar-ayer`),
  terminar: (choferId) => api.post(`/plan-dia/hoy/choferes/${choferId}/terminar`),
  reabrir: (choferId, vehiculoId = null) =>
    api.post(`/plan-dia/hoy/choferes/${choferId}/reabrir`, { vehiculoId }),
  choferesHoy: () => api.get("/plan-dia/hoy/choferes"),
  /** Los choferes que la filial puede elegir hoy: { requerido, choferes, solicitudAbierta }. */
  choferesDeRuta: (ubicacionId) => api.get("/plan-dia/hoy/ruta", { params: { ubicacionId } }),
  /** La filial sin chofer hoy pide un viaje de emergencia: { ubicacionId, motivo }. */
  solicitarEmergencia: (datos) => api.post("/plan-dia/solicitudes-emergencia", datos),
};
