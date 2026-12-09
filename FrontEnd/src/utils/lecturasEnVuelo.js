import { notificacionService } from "@/services/notificacionService";

/**
 * Avisos que el usuario acaba de abrir (o marcar con "Marcar todas"), compartidos por la campana
 * del sistema, la de Trámite y "Ver todas".
 *
 * El aviso se quita de la lista al instante, pero el POST que lo marca tarda: una carga de la
 * campana que salió antes de que el servidor lo guardara lo devuelve, y volvía a aparecer hasta la
 * siguiente carga completa (30 s). Por eso cada carga pasa por `sinLasMarcadas`: lo marcado se
 * sigue quitando hasta que una carga que empezó DESPUÉS de que el servidor confirmó ya no lo trae.
 * Si el POST falla, el id se suelta y el aviso vuelve en la próxima carga.
 *
 * El "reloj" es un contador, no la hora: dos cosas en el mismo milisegundo quedan en orden.
 */
let reloj = 0;
/** id -> momento (del contador) en que el servidor confirmó; null mientras el POST va en vuelo. */
const marcadas = new Map();

/** Llamarla justo antes de pedir la campana; pasar el valor a `sinLasMarcadas`. */
export const inicioDeCarga = () => ++reloj;

export const estaMarcada = (id) => marcadas.has(id);

function confirmar(ids) {
  const momento = ++reloj;
  ids.forEach((id) => {
    if (marcadas.has(id)) marcadas.set(id, momento);
  });
}

/**
 * Marca un aviso como leído en el servidor, sin que quien llama tenga que esperarlo.
 * @returns {Promise<boolean>} true si el servidor lo guardó.
 */
export function marcarLeida(id) {
  if (id == null) return Promise.resolve(false);
  marcadas.set(id, null);
  return notificacionService.marcarLeida(id).then(
    () => {
      confirmar([id]);
      return true;
    },
    () => {
      marcadas.delete(id);
      return false;
    },
  );
}

/**
 * "Marcar todas como leídas" de la lista que el usuario tiene a la vista: hasta el mayor id de
 * ella, para no marcar uno que llegó en el último instante sin que sonara. Lanza si falla.
 * @param {object[]} items La lista mostrada.
 */
export async function marcarTodasLeidas(items) {
  const ids = items.map((n) => n.notificacionId).filter((id) => id != null);
  const nuevas = ids.filter((id) => !marcadas.has(id));
  nuevas.forEach((id) => marcadas.set(id, null));
  const hastaId = ids.length ? Math.max(...ids) : undefined;
  try {
    const respuesta = await notificacionService.marcarTodasLeidas(hastaId);
    confirmar(ids);
    return respuesta;
  } catch (error) {
    nuevas.forEach((id) => marcadas.delete(id));
    throw error;
  }
}

/**
 * Quita de una carga de la campana lo marcado que el servidor todavía podía devolver, y lo
 * descuenta del total.
 * @param {object[]} items Lo que trajo la carga.
 * @param {number} total El total del servidor.
 * @param {number} inicio El valor de `inicioDeCarga()` tomado antes de pedirla.
 */
export function sinLasMarcadas(items, total, inicio) {
  if (!marcadas.size) return { items, total };
  const traidas = new Set(items.map((n) => n.notificacionId));
  for (const [id, confirmadaEn] of marcadas) {
    // Una carga posterior a la confirmación que ya no lo trae: el servidor lo tiene, se suelta.
    if (confirmadaEn != null && inicio > confirmadaEn && !traidas.has(id)) marcadas.delete(id);
  }
  const quedan = items.filter((n) => !marcadas.has(n.notificacionId));
  return { items: quedan, total: Math.max(0, total - (items.length - quedan.length)) };
}
