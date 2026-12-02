import { onMounted } from "vue";
import { notificacionService } from "@/services/notificacionService";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";

/** Cada cuánto se pregunta "¿llegó algo?" con la pestaña a la vista, en PC. */
export const CHEQUEO_PC_MS = 3000;
/** En el teléfono, cada 10 s: ahorra datos móviles y batería. */
export const CHEQUEO_TELEFONO_MS = 10000;
/** Tras un fallo (servidor caído, sin red) se espera esto antes de volver a preguntar. */
const ESPERA_TRAS_FALLO_MS = 30000;

/** Pantalla táctil sin mouse: un teléfono o una tableta. */
export const esTelefono = () =>
  typeof window !== "undefined" && window.matchMedia?.("(pointer: coarse)").matches === true;

/**
 * El chequeo rápido de la campana. Pregunta al servidor una marca de "lo último que llegó"
 * (GET /notificaciones/ultima, una lectura de índice) y, solo si cambió, llama a `alCambiar` para
 * cargar la campana completa, que es la que detecta lo nuevo y muestra el toast.
 *
 * No reemplaza la consulta completa de cada 30 s: la marca dice cuándo llega un aviso, no cuándo
 * se cierra uno, y el contador de la campana tiene que bajar cuando se atiende.
 *
 * Como useConsultaPeriodica, solo corre con la pestaña a la vista (con varias pestañas abiertas
 * no se multiplican las consultas) y pregunta enseguida al volver a ella.
 *
 * @param {() => unknown} alCambiar
 * @param {number} [cadaMs]
 */
export function useChequeoDeCampana(alCambiar, cadaMs) {
  const intervalo = cadaMs ?? (esTelefono() ? CHEQUEO_TELEFONO_MS : CHEQUEO_PC_MS);
  // undefined: todavía no hubo una lectura buena (la primera solo fija la marca).
  let marca;
  let pausaHasta = 0;

  async function chequear() {
    if (Date.now() < pausaHasta) return;
    try {
      const { data } = await notificacionService.ultima();
      const nueva = data?.marca ?? null;
      const cambio = marca !== undefined && nueva !== marca;
      marca = nueva;
      if (cambio) await alCambiar();
    } catch {
      // La consulta completa de cada 30 s sigue cubriendo; no se insiste cada 3 s contra un
      // servidor que no responde.
      pausaHasta = Date.now() + ESPERA_TRAS_FALLO_MS;
    }
  }

  onMounted(chequear);
  return useConsultaPeriodica(chequear, intervalo);
}
