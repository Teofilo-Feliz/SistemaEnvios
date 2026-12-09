<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { History, RotateCcw, Save } from "lucide-vue-next";
import { catalogoService } from "@/services/catalogoService";
import { configuracionService } from "@/services/configuracionService";
import { useEstadosStore } from "@/stores/estadosStore";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { statusMap } from "@/utils/status";

/**
 * Nombre y descripción de cada estado del envío. Solo cambia lo que se lee: el código, las
 * transiciones, si es final o activo y el color siguen igual, porque todo el sistema decide por el
 * código. Los retirados también se editan: siguen apareciendo en envíos viejos.
 *
 * La lista se pide al catálogo completo (con el id, que el guardado necesita; estadosStore solo
 * trae código y nombre). Al guardar se refresca también estadosStore, y el nombre nuevo se ve
 * enseguida en las etiquetas de toda la sesión.
 */
const LARGO_NOMBRE = 100;
const LARGO_DESCRIPCION = 500;
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const estadosStore = useEstadosStore();
const estados = ref([]);
const cargando = ref(true);
const fallo = ref(false);
// Lo que se está escribiendo en cada fila, por id. Se llena al cargar con lo guardado.
const borrador = reactive({});
const guardando = ref(null);

// El orden del recorrido (ida y vuelta) es el de statusMap; un código que no esté ahí va al final.
const ORDEN = Object.keys(statusMap);
const posicion = (codigo) => {
  const i = ORDEN.indexOf(codigo);
  return i === -1 ? ORDEN.length : i;
};
const ordenados = computed(() =>
  [...estados.value].sort(
    (a, b) => posicion(a.codigo) - posicion(b.codigo) || a.nombre.localeCompare(b.nombre, "es"),
  ),
);
// Solo las filas que ya tienen su borrador: el campo de texto escribe en él.
const conBorrador = computed(() => ordenados.value.filter((x) => borrador[x.estadoEnvioId]));
const grupos = computed(() => [
  {
    clave: "activos",
    titulo: "Estados en uso",
    ayuda: "En el orden del recorrido: de la filial a Tecnología y de vuelta a la filial.",
    estados: conBorrador.value.filter((x) => x.activo),
  },
  {
    clave: "retirados",
    titulo: "Retirados",
    ayuda: "Ya no se usan en envíos nuevos, pero siguen apareciendo en los viejos.",
    estados: conBorrador.value.filter((x) => !x.activo),
  },
]);

function llenarBorrador() {
  for (const e of estados.value)
    borrador[e.estadoEnvioId] = { nombre: e.nombre, descripcion: e.descripcion || "" };
}

// Tras volver a pedir la lista: una fila que no tenía borrador lo recibe, sin tocar las demás.
function completarBorrador() {
  for (const e of estados.value)
    borrador[e.estadoEnvioId] ??= { nombre: e.nombre, descripcion: e.descripcion || "" };
}

async function cargar() {
  cargando.value = true;
  // Siempre una consulta nueva al abrir: otro administrador pudo cambiar un nombre.
  try {
    // Todos, también los retirados.
    estados.value = await catalogoService.allStates({ soloActivos: false });
    fallo.value = false;
    llenarBorrador();
  } catch {
    fallo.value = true;
  } finally {
    cargando.value = false;
  }
}

/** Después de guardar: la lista de aquí y la de las etiquetas, a la vez. */
async function releer() {
  const [lista] = await Promise.all([
    catalogoService.allStates({ soloActivos: false }),
    estadosStore.refrescar(),
  ]);
  estados.value = lista;
}

// Igual que el servidor: espacios de sobra fuera, para no marcar como cambio un espacio al final.
const limpio = (texto) => (texto || "").trim().replace(/\s+/g, " ");
const cambio = (e) => {
  const b = borrador[e.estadoEnvioId];
  return (
    !!b && (limpio(b.nombre) !== e.nombre || (b.descripcion || "").trim() !== (e.descripcion || ""))
  );
};
const nombreVacio = (e) => !limpio(borrador[e.estadoEnvioId]?.nombre);

function deshacer(e) {
  borrador[e.estadoEnvioId] = { nombre: e.nombre, descripcion: e.descripcion || "" };
}

async function guardar(e) {
  const b = borrador[e.estadoEnvioId];
  const nombre = limpio(b.nombre);
  const descripcion = (b.descripcion || "").trim();
  if (!nombre) return;
  const cambiaNombre = nombre !== e.nombre;
  const html = cambiaNombre
    ? `<p><strong>${escapeHtml(e.nombre)}</strong> pasará a llamarse <strong>${escapeHtml(nombre)}</strong>.</p>` +
      "<p>Las etiquetas, los filtros y las listas mostrarán el nombre nuevo. El historial de los envíos conserva el nombre que el estado tenía en cada momento.</p>"
    : `<p>Cambia la descripción de <strong>${escapeHtml(e.nombre)}</strong>.</p>`;
  if (
    !(await confirmAction({
      title: cambiaNombre ? "¿Cambiar el nombre del estado?" : "¿Guardar la descripción?",
      html,
      confirmText: "Guardar",
    }))
  )
    return;
  guardando.value = e.estadoEnvioId;
  try {
    try {
      await configuracionService.renombrarEstado(e.estadoEnvioId, { nombre, descripcion });
    } catch (error) {
      ui.notify(error.userMessage || "No fue posible guardar el estado.", "error");
      return;
    }
    ui.notify(cambiaNombre ? "Nombre cambiado." : "Descripción guardada.", "success");
    emit("cambio");
    // Ya quedó guardado: si falla volver a leer, no se dice "No fue posible guardar".
    try {
      await releer();
    } catch {
      ui.notify("Guardado; no se pudo actualizar la lista.", "warning");
      return;
    }
    // Solo esta fila vuelve a lo guardado: lo que se esté escribiendo en otras no se pierde.
    const guardado = estados.value.find((x) => x.estadoEnvioId === e.estadoEnvioId);
    if (guardado) deshacer(guardado);
    completarBorrador();
  } finally {
    guardando.value = null;
  }
}

onMounted(cargar);
</script>

<template>
  <div class="cfg-block">
    <div v-if="cargando" class="cfg-empty">Cargando…</div>
    <div v-else-if="fallo && !estados.length" class="cfg-empty">
      <strong>No fue posible cargar los estados.</strong>
      <button type="button" class="btn btn-secondary" @click="cargar">
        <RotateCcw :size="15" /> Reintentar
      </button>
    </div>
    <template v-else>
      <section
        v-for="g in grupos.filter((x) => x.estados.length)"
        :key="g.clave"
        class="grupo-estados"
      >
        <header class="grupo-cabecera">
          <h3>{{ g.titulo }}</h3>
          <p>{{ g.ayuda }}</p>
        </header>
        <ul class="cfg-list">
          <li
            v-for="e in g.estados"
            :key="e.estadoEnvioId"
            class="estado-fila"
            :class="{ 'is-inactive': !e.activo }"
          >
            <code class="codigo">{{ e.codigo }}</code>
            <div class="campos">
              <label class="campo">
                <span>Nombre</span>
                <input
                  v-model="borrador[e.estadoEnvioId].nombre"
                  class="form-control"
                  :maxlength="LARGO_NOMBRE"
                  :aria-label="`Nombre de ${e.codigo}`"
                  @keydown.enter.prevent="cambio(e) && !nombreVacio(e) && guardar(e)"
                />
              </label>
              <label class="campo">
                <span>Descripción <small>(opcional)</small></span>
                <textarea
                  v-model="borrador[e.estadoEnvioId].descripcion"
                  class="form-control"
                  rows="2"
                  :maxlength="LARGO_DESCRIPCION"
                  :aria-label="`Descripción de ${e.codigo}`"
                />
              </label>
            </div>
            <div v-if="cambio(e)" class="acciones">
              <small v-if="nombreVacio(e)" class="aviso">Escriba el nombre.</small>
              <button
                type="button"
                class="btn btn-ghost"
                :disabled="guardando === e.estadoEnvioId"
                @click="deshacer(e)"
              >
                Deshacer
              </button>
              <button
                type="button"
                class="btn btn-primary"
                :disabled="nombreVacio(e) || guardando === e.estadoEnvioId"
                @click="guardar(e)"
              >
                <Save :size="15" /> Guardar
              </button>
            </div>
          </li>
        </ul>
      </section>
      <p class="nota">
        <History :size="15" />
        El historial conserva el nombre que tenía el estado en cada momento.
      </p>
    </template>
  </div>
</template>

<style scoped>
.grupo-estados + .grupo-estados {
  border-top: 1px solid var(--border);
}
.grupo-cabecera {
  padding: 16px 18px 6px;
}
.grupo-cabecera h3 {
  margin: 0;
  font-size: 14px;
  font-weight: 600;
  color: #22323c;
}
.grupo-cabecera p {
  margin: 2px 0 0;
  color: var(--muted);
  font-size: 13px;
}
.estado-fila {
  display: grid;
  gap: 8px;
  padding: 12px 18px;
}
.estado-fila + .estado-fila {
  border-top: 1px solid var(--border);
}
.codigo {
  justify-self: start;
  padding: 1px 6px;
  border-radius: 6px;
  background: var(--cfg-soft);
  color: var(--muted);
  font-size: 12px;
  overflow-wrap: anywhere;
}
.campos {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr);
  gap: 10px;
}
.campo {
  display: grid;
  gap: 4px;
  min-width: 0;
}
.campo > span {
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}
.campo small {
  font-weight: 400;
}
.campo textarea {
  resize: vertical;
}
.is-inactive .campo input {
  color: var(--muted);
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
}
.aviso {
  margin-right: auto;
  color: var(--cfg-warn);
  font-size: 13px;
}
.nota {
  display: flex;
  gap: 8px;
  align-items: flex-start;
  margin: 0;
  padding: 12px 18px;
  border-top: 1px solid var(--border);
  background: var(--cfg-soft);
  color: var(--muted);
  font-size: 13px;
}
.nota svg {
  flex: none;
  margin-top: 2px;
}
.cfg-empty .btn {
  margin-top: 10px;
}
@media (max-width: 640px) {
  .campos {
    grid-template-columns: minmax(0, 1fr);
  }
  .grupo-cabecera,
  .estado-fila,
  .nota {
    padding-inline: 14px;
  }
}
</style>
