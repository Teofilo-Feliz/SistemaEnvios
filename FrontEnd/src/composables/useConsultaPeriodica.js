import { onBeforeUnmount, onMounted } from "vue";

/**
 * Repite una consulta cada cierto tiempo mientras la pantalla está a la vista.
 *
 * Para lo que useRefrescoAlVolver no cubre: mirar la pantalla mientras otra persona actúa, como
 * la filial esperando a que el chofer confirme. Se pausa con la pestaña oculta —nadie mira, no
 * hay por qué consultar— y se detiene sola al salir de la pantalla. `detener()` la corta antes,
 * cuando ya no hay nada que esperar.
 *
 * @param {() => unknown} consultar
 * @param {number} cadaMs
 */
export function useConsultaPeriodica(consultar, cadaMs) {
  let temporizador = null;
  let activa = true;
  // Una consulta en vuelo puede responder después de desmontar la pantalla y pedir reanudar:
  // sin esto quedaba un temporizador huérfano consultando para siempre.
  let destruida = false;

  function programar() {
    clearTimeout(temporizador);
    if (destruida || !activa || document.visibilityState !== "visible") return;
    temporizador = setTimeout(async () => {
      try {
        await consultar();
      } finally {
        programar();
      }
    }, cadaMs);
  }

  function alCambiarVisibilidad() {
    if (document.visibilityState === "visible" && activa) {
      consultar();
      programar();
    } else clearTimeout(temporizador);
  }

  function detener() {
    activa = false;
    clearTimeout(temporizador);
  }

  function reanudar() {
    if (destruida || activa) return;
    activa = true;
    programar();
  }

  onMounted(() => {
    document.addEventListener("visibilitychange", alCambiarVisibilidad);
    programar();
  });
  onBeforeUnmount(() => {
    destruida = true;
    detener();
    document.removeEventListener("visibilitychange", alCambiarVisibilidad);
  });

  return { detener, reanudar };
}
