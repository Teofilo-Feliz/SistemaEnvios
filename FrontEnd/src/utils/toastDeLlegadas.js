import { esUrgente } from "@/composables/useAvisoDeNuevas";
import { tituloNotificacion } from "@/utils/destinoNotificacion";

/** Lo que dura el toast de una notificación que no es urgente (la urgente no se cierra sola). */
const DURACION_LLEGADA = 8000;

/**
 * Toast de lo que acaba de llegar a la campana. Una sola notificación: su título, su mensaje y
 * "Ver". Varias en la misma consulta: un solo toast con cuántas son y "Ver todas" (diez toasts
 * a la vez no se leen). Si alguna es urgente, el toast va en rojo y no se cierra solo.
 *
 * @param {ReturnType<import("@/stores/uiStore").useUiStore>} ui
 * @param {object[]} llegadas Las nuevas que trajo la página consultada.
 * @param {{ ver: (item: object) => void, verTodas: (items: object[]) => void }} acciones
 *   `verTodas` recibe las llegadas, para ir a la pantalla donde se atienden si es una sola.
 * @param {number} [cantidad] Cuántas llegaron en total: puede ser más que `llegadas` si no
 *   cupieron todas en la página.
 */
export function toastDeLlegadas(ui, llegadas, { ver, verTodas }, cantidad = llegadas?.length ?? 0) {
  if (!llegadas?.length) return;
  const total = Math.max(cantidad, llegadas.length);
  const urgentes = llegadas.filter((n) => esUrgente(n.tipo)).length;
  const tipo = urgentes ? "urgente" : "aviso";
  const comun = { persistente: urgentes > 0, duracion: DURACION_LLEGADA };

  if (total === 1) {
    const [item] = llegadas;
    ui.notify(item.mensaje || "", tipo, {
      ...comun,
      titulo: tituloNotificacion(item) || "Notificación nueva",
      accion: { texto: "Ver", alHacer: () => ver(item) },
    });
    return;
  }

  const mensaje = urgentes
    ? urgentes === 1
      ? "Una de ellas requiere atención."
      : `${urgentes} de ellas requieren atención.`
    : "Están en la campana.";
  ui.notify(mensaje, tipo, {
    ...comun,
    titulo: `${total} notificaciones nuevas`,
    accion: { texto: "Ver todas", alHacer: () => verTodas(llegadas) },
  });
}
