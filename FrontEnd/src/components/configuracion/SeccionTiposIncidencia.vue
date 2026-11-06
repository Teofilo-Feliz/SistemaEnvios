<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { Lock, Package, Pencil, Plus, Route } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { configuracionService } from "@/services/configuracionService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { AMBITO_EQUIPO, AMBITO_TRAMO, cargarTiposIncidencia } from "@/utils/tiposIncidencia";
import { pedirNombre } from "./pedirNombre";

/**
 * Tipos de incidencia. Cada uno es de un ámbito: "del viaje" (lo que le pasa al chofer o al
 * vehículo; es lo que se elige al cambiar de chofer en ruta) o "de los equipos" (faltan o se
 * dañaron equipos concretos). Los de sistema se pueden renombrar y desactivar, no borrar.
 */
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const tipos = ref([]);
const cargando = ref(true);
const guardando = ref(false);
const nuevo = reactive({ nombre: "", ambito: AMBITO_TRAMO });

const AMBITOS = [
  {
    clave: AMBITO_TRAMO,
    titulo: "Problemas del viaje",
    ayuda:
      "Le pasan al chofer o al vehículo. Se eligen al reportar un problema en el camino o al cambiar de chofer.",
    icono: Route,
  },
  {
    clave: AMBITO_EQUIPO,
    titulo: "Problemas con los equipos",
    ayuda: "Afectan a equipos concretos del envío. Piden indicar cuáles.",
    icono: Package,
  },
];
const porAmbito = computed(() =>
  Object.fromEntries(
    AMBITOS.map((a) => [a.clave, tipos.value.filter((t) => t.ambito === a.clave)]),
  ),
);
const ambitoNuevo = computed(() => AMBITOS.find((a) => a.clave === nuevo.ambito));

async function cargar() {
  cargando.value = true;
  try {
    tipos.value = (await configuracionService.tiposIncidencia()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los tipos de incidencia.", "error");
  } finally {
    cargando.value = false;
  }
}

/** Tras cambiar el catálogo, las demás pantallas de esta sesión deben ver lo nuevo. */
async function recargar() {
  emit("cambio");
  await cargar();
  cargarTiposIncidencia({ forzar: true }).catch(() => {});
}

async function crear() {
  const nombre = nuevo.nombre.trim();
  if (!nombre) return;
  if (
    !(await confirmAction({
      title: "¿Agregar este tipo de incidencia?",
      html: `<p><strong>${escapeHtml(nombre)}</strong>, en «${ambitoNuevo.value.titulo.toLowerCase()}».</p><p>${ambitoNuevo.value.ayuda} El grupo no se puede cambiar después.</p>`,
      confirmText: "Agregar",
    }))
  )
    return;
  guardando.value = true;
  try {
    await configuracionService.crearTipoIncidencia({ nombre, ambito: nuevo.ambito });
    nuevo.nombre = "";
    ui.notify(`«${nombre}» agregado.`, "success");
    await recargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible agregar el tipo.", "error");
  } finally {
    guardando.value = false;
  }
}

async function renombrar(t) {
  const nombre = await pedirNombre({
    title: "Cambiar nombre",
    actual: t.nombre,
    ayuda: "Las incidencias ya registradas con este tipo mostrarán el nombre nuevo.",
  });
  if (!nombre) return;
  try {
    await configuracionService.renombrarTipoIncidencia(t.codigo, nombre);
    ui.notify("Nombre cambiado.", "success");
    await recargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el nombre.", "error");
  }
}

async function alternar(t) {
  if (
    !(await confirmAction({
      title: t.activo ? `¿Desactivar «${t.nombre}»?` : `¿Activar «${t.nombre}»?`,
      text: t.activo
        ? "Dejará de ofrecerse en las incidencias nuevas. Las ya registradas lo conservan."
        : "Volverá a ofrecerse en las incidencias nuevas.",
      confirmText: t.activo ? "Desactivar" : "Activar",
    }))
  )
    return;
  try {
    await configuracionService.cambiarTipoIncidenciaActivo(t.codigo, !t.activo);
    await recargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el tipo.", "error");
  }
}

onMounted(cargar);
</script>

<template>
  <div class="cfg-block">
    <form class="cfg-add" @submit.prevent="crear">
      <input
        v-model="nuevo.nombre"
        class="form-control"
        maxlength="100"
        placeholder="Nombre del tipo nuevo, por ejemplo Robo del vehículo"
        aria-label="Nombre del tipo de incidencia nuevo"
      />
      <select v-model="nuevo.ambito" class="form-control grupo" aria-label="Grupo">
        <option v-for="a in AMBITOS" :key="a.clave" :value="a.clave">{{ a.titulo }}</option>
      </select>
      <button class="btn btn-primary" :disabled="guardando || !nuevo.nombre.trim()">
        <Plus :size="15" /> Agregar tipo
      </button>
    </form>

    <div v-if="cargando" class="cfg-empty">Cargando…</div>
    <template v-else>
      <section v-for="a in AMBITOS" :key="a.clave" class="grupo-tipos">
        <header class="grupo-cabecera">
          <span class="grupo-icono"><component :is="a.icono" :size="16" /></span>
          <div>
            <h3>{{ a.titulo }}</h3>
            <p>{{ a.ayuda }}</p>
          </div>
        </header>
        <div v-if="!porAmbito[a.clave].length" class="cfg-empty">
          Todavía no hay tipos en este grupo.
        </div>
        <ul v-else class="cfg-list">
          <li
            v-for="t in porAmbito[a.clave]"
            :key="t.codigo"
            class="cfg-item"
            :class="{ 'is-inactive': !t.activo }"
          >
            <div class="cfg-item-main">
              <span class="cfg-item-name">
                {{ t.nombre }}
                <Lock
                  v-if="t.sistema"
                  :size="12"
                  class="candado"
                  aria-label="Tipo del sistema: se puede renombrar y desactivar, no borrar"
                />
              </span>
              <span v-if="!t.activo" class="cfg-item-sub">No se ofrece en incidencias nuevas</span>
            </div>
            <button
              type="button"
              class="cfg-icon-btn"
              :title="`Cambiar nombre de ${t.nombre}`"
              :aria-label="`Cambiar nombre de ${t.nombre}`"
              @click="renombrar(t)"
            >
              <Pencil :size="15" />
            </button>
            <Interruptor
              pequeno
              :activo="t.activo"
              :etiqueta="`${t.nombre} activo`"
              @alternar="alternar(t)"
            />
          </li>
        </ul>
      </section>
    </template>
  </div>
</template>

<style scoped>
.grupo {
  flex: 0 1 230px;
}
.grupo-tipos + .grupo-tipos {
  border-top: 1px solid var(--border);
}
.grupo-cabecera {
  display: flex;
  gap: 12px;
  align-items: flex-start;
  padding: 16px 18px 10px;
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
  font-size: 12px;
  max-width: 64ch;
}
.grupo-icono {
  display: grid;
  place-items: center;
  width: 30px;
  height: 30px;
  flex: none;
  border-radius: 8px;
  background: #f3f6f8;
  color: var(--primary);
}
.candado {
  margin-left: 4px;
  color: var(--muted);
  vertical-align: -1px;
}
</style>
