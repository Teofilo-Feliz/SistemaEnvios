// Las acciones del inventario (AccionInventarioEnum) en palabras y con su tono. Las usan el
// historial de asignaciones de la ficha del equipo y la ventana de cada viaje.
// La API manda el texto ("Baja"); se acepta también el número (1-5).
const ACCIONES = ["CargaInicial", "Alta", "Asignacion", "QuitarDeFilial", "Baja"];
const ETIQUETA_ACCION = {
  // No es un movimiento: es la filial que tenía cada equipo cuando empezó a llevarse el historial.
  CargaInicial: "Inicio del historial",
  Alta: "Alta en Tecnología",
  Asignacion: "Asignado a filial",
  QuitarDeFilial: "Quitado de la filial",
  Baja: "Descartado",
};
const TONO_ACCION = {
  CargaInicial: "tone-neutral",
  Alta: "tone-primary",
  Asignacion: "tone-success",
  QuitarDeFilial: "tone-warning",
  Baja: "tone-neutral",
};
const claveAccion = (accion) =>
  typeof accion === "number" ? ACCIONES[accion - 1] || "" : String(accion ?? "");

export const etiquetaAccion = (accion) =>
  ETIQUETA_ACCION[claveAccion(accion)] || String(accion ?? "—");
export const tonoAccion = (accion) => TONO_ACCION[claveAccion(accion)] || "tone-neutral";
export const esCargaInicial = (accion) => claveAccion(accion) === "CargaInicial";
