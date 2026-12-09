import { useEstadosStore } from "@/stores/estadosStore";

/**
 * Color de la etiqueta de cada estado, por código. El nombre que se muestra sale de la base
 * (EstadosEnvio.Nombre, que el superadministrador puede cambiar en Configuración) a través de
 * estadosStore; el `label` de aquí es solo el respaldo mientras los estados no han llegado, si
 * la consulta falló o si el código no está en la base (las claves viejas en inglés, "open"…).
 * Por eso cada `label` repite el nombre que la base tiene sembrado.
 *
 * El orden importa: es el del recorrido (ida a Tecnología y vuelta a la filial) y así lista la
 * sección Nombres de los estados. Los retirados van al final.
 */
export const statusMap = {
  // ───── Ida: de la filial a Tecnología ─────
  EN_FILIAL: { label: "En filial", tone: "neutral" },
  // Custodia por chofer. Entregado: quien entregó sigue respondiendo hasta que el chofer
  // confirme. Recibido: el chofer ya respondió por los equipos (pasa a tránsito enseguida).
  ENTREGADO_CHOFER: { label: "Entregado a chofer", tone: "warning" },
  RECIBIDO_CHOFER: { label: "Recibido por chofer", tone: "info" },
  DESPACHADO_TRANSPORTE_PRIVADO: {
    label: "Despachado por transporte privado",
    tone: "info",
  },
  EN_TRANSITO: { label: "En tránsito", tone: "primary" },
  // Algo pasó en el camino: el envío todavía va en camino, no se ha recibido.
  INCIDENCIA_TRANSPORTACION: {
    label: "En camino con incidencia",
    tone: "danger",
  },
  // El chofer lo dejó en la sede y falta que Transportación confirme con su propia sesión.
  PENDIENTE_RECEPCION_TRANSPORTACION: {
    label: "Por confirmar en Transportación",
    tone: "warning",
  },
  RECIBIDO_TRANSPORTACION: {
    label: "Recibido por transportación",
    tone: "success",
  },
  // Trámite y Archivo lo tiene: recogido en Transportación (como el recibido por chofer) y
  // entregado en Tecnología, falta que Tecnología lo verifique (como el entregado en filial).
  RECIBIDO_TRAMITE_ARCHIVO: { label: "Recibido por Trámite y Archivo", tone: "info" },
  ENTREGADO_TECNOLOGIA: { label: "Entregado a Tecnología, por confirmar", tone: "warning" },
  ESPERA_TECNOLOGIA: { label: "En espera de tecnología", tone: "warning" },
  // El código en base es EN_REVISION; EN_REVISION_TECNOLOGIA nunca existió como estado, pero
  // se conserva por si alguna vista todavía lo pasa a mano.
  EN_REVISION: { label: "En proceso de revisión", tone: "primary" },
  EN_REVISION_TECNOLOGIA: { label: "En proceso de revisión", tone: "primary" },
  RECIBIDO_TECNOLOGIA: { label: "Recibido por tecnología", tone: "success" },
  // Llegó pero algo venía mal: se distingue del recibido normal porque pide seguimiento.
  RECIBIDO_TECNOLOGIA_INCIDENCIA: {
    label: "Recibido por Tecnología con incidencia",
    tone: "danger",
  },

  // ───── Vuelta: de Tecnología a la filial ─────
  PREPARACION_TECNOLOGIA: {
    label: "En preparación de tecnología",
    tone: "neutral",
  },
  DESPACHADO_TECNOLOGIA: { label: "Entregado a transportación", tone: "info" },
  // Transportación lo tiene y debe asignarle chofer. El nombre dice qué falta, no dónde está:
  // "en transportación" no le decía a nadie que el envío estaba parado esperando.
  EN_TRANSPORTACION: { label: "Espera asignación de chofer", tone: "warning" },
  // El chofer lo dejó en la filial y falta que la filial verifique los equipos.
  PENDIENTE_RECEPCION_FILIAL: {
    label: "Entregado en filial, por verificar",
    tone: "warning",
  },
  RECIBIDO_FILIAL: { label: "Recibido en filial", tone: "success" },
  RECIBIDO_FILIAL_INCIDENCIA: { label: "Recibido en filial con incidencia", tone: "danger" },
  CERRADO: { label: "Cerrado", tone: "success" },

  // ───── Retirados del flujo; se conservan para que el historial de envíos viejos siga legible ─────
  ENTREGADO_TRANSPORTACION: {
    label: "Entregado a transportación (flujo anterior)",
    tone: "info",
  },
  PENDIENTE_CONFIRMACION_TRANSPORTE: {
    label: "Pendiente de confirmación",
    tone: "warning",
  },
  CONFIRMADO_TRANSPORTACION: {
    label: "Confirmado por transportación",
    tone: "info",
  },
  TRANSPORTE_ASIGNADO: { label: "Chofer asignado", tone: "info" },
  DESPACHADO_TRANSPORTACION: { label: "Despachado por transportación", tone: "info" },
  RECEPCION_VALIDADA_FILIAL: {
    label: "Recepción validada en filial",
    tone: "success",
  },

  // Claves de pantallas viejas y de incidencias: no son estados de la base.
  branch: { label: "En filial", tone: "neutral" },
  transport_delivered: { label: "Entregado a transportación", tone: "info" },
  transport_pending: { label: "Pendiente confirmación", tone: "warning" },
  transport_confirmed: { label: "Confirmado por transportación", tone: "info" },
  transit: { label: "En tránsito", tone: "primary" },
  transport_received: { label: "Recibido por transportación", tone: "success" },
  tech_pending: { label: "En espera de tecnología", tone: "warning" },
  review: { label: "En proceso de revisión", tone: "primary" },
  tech_received: { label: "Recibido por tecnología", tone: "success" },
  technology_dispatch: { label: "Despachado por tecnología", tone: "info" },
  branch_pending: {
    label: "Pendiente de recepción en filial",
    tone: "warning",
  },
  branch_received: { label: "Recibido en filial", tone: "success" },
  branch_validated: { label: "Recepción validada en filial", tone: "success" },
  incident: { label: "Recibido con incidencia", tone: "danger" },
  closed: { label: "Cerrado", tone: "success" },
  open: { label: "Abierta", tone: "danger" },
  resolved: { label: "Resuelta", tone: "success" },
};

/** El nombre de respaldo (el de siempre) de un código, o null si no lo conoce. */
export const etiquetaRespaldo = (codigo) => statusMap[codigo]?.label ?? null;

/**
 * Nombre y color del estado. El nombre es el vigente en la base (estadosStore, que ya cae en el
 * de respaldo si no lo tiene); el color, siempre el de aquí: no es configurable.
 */
export function getStatus(status) {
  const tone = statusMap[status]?.tone || "neutral";
  return { label: useEstadosStore().nombre(status), tone };
}
