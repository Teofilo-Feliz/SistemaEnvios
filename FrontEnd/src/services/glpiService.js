import api from "./api";

export const glpiService = {
  // Equipo asociado al ticket, para autocompletar. Devuelve { ticket, equipo } y equipo puede
  // venir null: hay tickets sin activo asociado y eso no es un error.
  equipoDeTicket: (ticket) => api.get(`/glpi/ticket/${encodeURIComponent(ticket)}/equipo`),
};

/**
 * Si el error significa "la mesa de ayuda no respondió": el servidor lo dice con 502, y si el
 * navegador se cansó de esperar no llega respuesta. En los dos casos la persona puede seguir
 * escribiendo los datos a mano; no es un ticket rechazado.
 */
export const glpiNoResponde = (error) =>
  error?.response?.status === 502 || error?.code === "ECONNABORTED" || error?.code === "ETIMEDOUT";

/** El aviso que ve la persona cuando GLPI no responde al buscar un ticket. */
export const AVISO_GLPI_CAIDO =
  "El sistema gestor de tickets no responde. Por favor, comuníquese con Tecnología. Mientras tanto, puede escribir los datos del equipo a mano.";
