import { reactive } from "vue";
import api from "@/services/api";

/**
 * Tipos de incidencia. Vienen del catálogo del backend (los administra el perfil Global en
 * Configuración); aquí solo se guardan en memoria de la sesión. El código es el que guarda el
 * backend; el nombre es el que ve la gente.
 *
 * Ámbitos: TRAMO (problema del viaje; lo admite un cambio de chofer en ruta) y EQUIPO (faltan o
 * se dañaron equipos; exige indicar cuáles).
 */
export const AMBITO_TRAMO = "TRAMO";
export const AMBITO_EQUIPO = "EQUIPO";

/** Nombres de los seis de sistema, solo para mostrar algo mientras llega el catálogo. */
const RESPALDO = {
  AVERIA: "Avería del vehículo",
  ACCIDENTE: "Accidente",
  SALUD: "Salud del chofer",
  FALTANTE: "Faltan equipos",
  DANO: "Equipos dañados",
  OTRO: "Otro",
};

const estado = reactive({ lista: [], cargado: false });
let pendiente = null;

/**
 * Carga el catálogo una vez por sesión (o de nuevo con `forzar`, tras cambiarlo en
 * Configuración). El chofer no puede leer /tipos-incidencia y usa su propio endpoint, que trae
 * solo los activos.
 */
export function cargarTiposIncidencia({ chofer = false, forzar = false } = {}) {
  if (estado.cargado && !forzar) return Promise.resolve(estado.lista);
  if (pendiente && !forzar) return pendiente;
  const peticion = chofer
    ? api.get("/chofer/tipos-incidencia")
    : api.get("/tipos-incidencia", { params: { soloActivos: false } });
  pendiente = peticion
    .then(({ data }) => {
      estado.lista = Array.isArray(data) ? data : [];
      estado.cargado = true;
      return estado.lista;
    })
    .finally(() => {
      pendiente = null;
    });
  return pendiente;
}

/** Los activos, de un ámbito o de todos: lo que se ofrece al registrar una incidencia nueva. */
export function tiposActivos(ambito = null) {
  return estado.lista.filter((x) => x.activo && (!ambito || x.ambito === ambito));
}

/** Todos, incluidos los inactivos: para filtrar incidencias viejas. */
export function todosLosTipos() {
  return estado.lista;
}

export function esTipoPorEquipo(codigo) {
  return estado.lista.some((x) => x.codigo === codigo && x.ambito === AMBITO_EQUIPO);
}

export const nombreTipoIncidencia = (codigo) =>
  codigo ? estado.lista.find((x) => x.codigo === codigo)?.nombre || RESPALDO[codigo] || codigo : "";
