import { onBeforeUnmount, onMounted } from "vue";
import { REGLAS_POR_OMISION, useReglasStore } from "@/stores/reglasStore";

/**
 * Repite una consulta cada cierto tiempo mientras la pantalla está a la vista.
 *
 * Para lo que useRefrescoAlVolver no cubre: mirar la pantalla mientras otra persona actúa, como
 * la filial esperando a que el chofer confirme. Se pausa con la pestaña oculta —nadie mira, no
 * hay por qué consultar— y se detiene sola al salir de la pantalla. `detener()` la corta antes,
 * cuando ya no hay nada que esperar.
 *
 * Sin `cadaMs`, usa el intervalo de actualización de pantallas de Configuración (un solo valor
 * para todas). Se lee cada vez que se programa la siguiente consulta: si el superadministrador lo
 * cambia, la pantalla abierta lo toma en la próxima vuelta, sin recargar. Hasta que lleguen las
 * reglas, el store tiene los 30 s de siempre.
 *
 * @param {() => unknown} consultar
 * @param {number} [cadaMs] Para las esperas que no siguen el intervalo de las pantallas (las de un
 *   QR, el aviso de GLPI apagada, el chequeo liviano de la campana).
 */
export function useConsultaPeriodica(consultar, cadaMs) {
  // El store solo se pide cuando hace falta: quien pasa su propio intervalo no depende de él.
  const reglas = cadaMs === undefined ? useReglasStore().reglas : null;
  const intervalo = () =>
    cadaMs ??
    (reglas?.segActualizacionPantallas ?? REGLAS_POR_OMISION.segActualizacionPantallas) * 1000;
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
    }, intervalo());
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
