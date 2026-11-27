import { ref } from "vue";

const sinReglas = () => ({ logic: "AND", rules: [] });

/**
 * Vuelve a la primera página y recarga UNA vez.
 *
 * Las pantallas paginadas tienen `watch(page, cargar)`. Hacer `page = 1` y además `cargar()`
 * disparaba dos consultas cuando no se estaba en la página 1, y si la primera llegaba de última
 * dejaba en pantalla un resultado viejo. Si ya está en la 1, el watch no salta y se carga aquí;
 * si no, basta con cambiar la página.
 */
export function volverAPrimeraPagina(page, cargar) {
  if (page.value === 1) return cargar();
  page.value = 1;
}

/**
 * El estado del filtro avanzado (AdvancedFilter) de una pantalla paginada. El filtro completo
 * (grupos, Y/O, todos los operadores) lo resuelve el servidor: `parametroFiltro()` es lo que va
 * en la consulta.
 *
 * @param {{ page: import("vue").Ref<number>, cargar: () => any, inicial?: object }} opciones
 */
export function useFiltroAvanzado({ page, cargar, inicial = null }) {
  const filtro = ref(inicial || sinReglas());

  function buscar(nuevo) {
    filtro.value = nuevo;
    return volverAPrimeraPagina(page, cargar);
  }

  function limpiar() {
    filtro.value = sinReglas();
    return volverAPrimeraPagina(page, cargar);
  }

  const parametroFiltro = () =>
    filtro.value.rules?.length ? { filtro: JSON.stringify(filtro.value) } : {};

  return { filtro, buscar, limpiar, parametroFiltro };
}

/**
 * Los estados que tiene sentido ofrecer en el filtro de estado actual. Fuera quedan:
 * - los de paso (dePaso): marcan un momento del historial y en el mismo instante el envío pasa
 *   al siguiente, como "Recibido por chofer" → "En tránsito". Ningún envío se queda en ellos;
 * - los desactivados, del flujo anterior;
 * - con `soloCodigos`, los que la pantalla ya excluye de su lista (Transportación solo ve sus etapas).
 * Filtrar por cualquiera de esos siempre daba "sin resultados".
 */
export function estadosParaFiltro(estados, { soloCodigos = null } = {}) {
  return estados
    .filter((x) => x.activo && !x.dePaso && (!soloCodigos || soloCodigos.includes(x.codigo)))
    .map((x) => ({ value: String(x.estadoEnvioId), label: x.nombre }));
}

const esTecnologia = (x) => x.tipo === 2 || x.tipo === "Tecnologia";

/**
 * Las ubicaciones que tiene sentido ofrecer en el filtro. Un usuario de filial solo ve lo suyo, así
 * que ofrecerle otras filiales solo daba búsquedas vacías (Azua filtrando por Barahona).
 * - Envíos: su filial y Tecnología (sus envíos siempre van entre las dos).
 * - Equipos: solo su filial (su lista es lo que está en su local).
 * Los demás perfiles ven todas.
 */
export function ubicacionesParaFiltro(ubicaciones, auth, { incluirTecnologia = false } = {}) {
  if (!auth.esFilial) return ubicaciones;
  const propia = auth.perfil?.ubicacionId;
  return ubicaciones.filter(
    (x) => (propia != null && x.ubicacionId === propia) || (incluirTecnologia && esTecnologia(x)),
  );
}
