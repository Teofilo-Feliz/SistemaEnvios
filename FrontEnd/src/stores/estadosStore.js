import { computed, ref } from "vue";
import { defineStore } from "pinia";
import { configuracionService } from "@/services/configuracionService";
import { etiquetaRespaldo } from "@/utils/status";

/**
 * Los estados del envío con el nombre y la descripción vigentes en la base, que el
 * superadministrador puede cambiar en Configuración (Nombres de los estados). La base es la única
 * fuente del nombre: las etiquetas, los filtros y las listas lo toman de aquí, y status.js se queda
 * con el color.
 *
 * Salen de GET /api/estados-envio/nombres, que lee cualquier usuario con sesión (también el chofer
 * y Trámite, sin envios.consultar): [{ codigo, nombre, descripcion, activo, esFinal }], por id.
 *
 * Se piden una vez por sesión, sin frenar la navegación: mientras no llegan (o si la consulta
 * falló) se muestran los nombres de siempre, que son los mismos que la base tiene sembrados.
 * Configuración los vuelve a pedir al guardar.
 *
 * Esto es el nombre ACTUAL del estado. El historial muestra el que el estado tenía en cada
 * momento (NombreEstado de la fila), no este.
 */
export const useEstadosStore = defineStore("estados", () => {
  const estados = ref([]);
  const cargados = ref(false);
  const porCodigo = computed(() => new Map(estados.value.map((x) => [x.codigo, x])));
  // Igual que reglasStore: cada consulta lleva un número y solo la última escribe, para que una
  // vieja que llega tarde (salió antes de guardar) no pise el nombre nuevo.
  let enCurso = null;
  let ultima = 0;

  async function consultar(numero) {
    try {
      const { data } = await configuracionService.nombresEstados();
      if (numero !== ultima || !Array.isArray(data)) return;
      estados.value = data;
      cargados.value = true;
    } catch {
      // Quedan los nombres que hubiera (los de siempre si es la primera vez); la próxima
      // navegación lo vuelve a intentar.
    }
  }

  function pedir() {
    const numero = ++ultima;
    const promesa = consultar(numero).finally(() => {
      if (enCurso === promesa) enCurso = null;
    });
    enCurso = promesa;
    return promesa;
  }

  /**
   * Una vez por sesión: ya cargados, no se vuelven a pedir. Varias llamadas a la vez comparten
   * la consulta. Si falló, la siguiente llamada (la próxima navegación) reintenta.
   */
  function cargar() {
    if (cargados.value) return Promise.resolve();
    return enCurso ?? pedir();
  }

  /** Siempre una consulta nueva: Configuración la pide después de guardar un nombre. */
  function refrescar() {
    return pedir();
  }

  /** Nombre vigente del estado; si la base no lo tiene, el de siempre; si tampoco, el código. */
  function nombre(codigo) {
    return (
      porCodigo.value.get(codigo)?.nombre || etiquetaRespaldo(codigo) || codigo || "Sin estado"
    );
  }

  function descripcion(codigo) {
    return porCodigo.value.get(codigo)?.descripcion || "";
  }

  return { estados, cargados, cargar, refrescar, nombre, descripcion };
});
