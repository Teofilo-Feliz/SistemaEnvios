<script setup>
import { computed, onMounted, ref } from "vue";
import { Pencil, Plus, Search } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { configuracionService } from "@/services/configuracionService";
import { todasLasPaginas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";
import { pedirNombre } from "./pedirNombre";

/**
 * Tipos de equipo (Laptop, Monitor…). No se borran: hay equipos que los usan. Un tipo inactivo
 * deja de ofrecerse al registrar equipos nuevos; los que ya lo tienen lo conservan.
 */
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const tipos = ref([]);
const cargando = ref(true);
const nuevo = ref("");
const buscar = ref("");
const guardando = ref(false);

// El catálogo es corto: se trae completo y se filtra aquí, sin paginar.
const visibles = computed(() => {
  const termino = buscar.value.trim().toLowerCase();
  return termino
    ? tipos.value.filter((t) => t.nombre.toLowerCase().includes(termino))
    : tipos.value;
});
const activos = computed(() => tipos.value.filter((t) => t.activo).length);

async function cargar() {
  cargando.value = true;
  try {
    tipos.value = await todasLasPaginas((p) => configuracionService.tiposEquipo(p));
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los tipos de equipo.", "error");
  } finally {
    cargando.value = false;
  }
}

async function crear() {
  const nombre = nuevo.value.trim();
  if (!nombre) return;
  if (
    !(await confirmAction({
      title: "¿Agregar este tipo de equipo?",
      text: `«${nombre}» se podrá elegir al registrar equipos nuevos.`,
      confirmText: "Agregar",
    }))
  )
    return;
  guardando.value = true;
  try {
    await configuracionService.crearTipoEquipo(nombre);
    nuevo.value = "";
    ui.notify(`«${nombre}» agregado.`, "success");
    emit("cambio");
    await cargar();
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
    ayuda: "Los equipos que ya tienen este tipo mostrarán el nombre nuevo.",
  });
  if (!nombre) return;
  try {
    await configuracionService.renombrarTipoEquipo(t.tipoEquipoId, nombre);
    ui.notify("Nombre cambiado.", "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el nombre.", "error");
  }
}

async function alternar(t) {
  if (
    !(await confirmAction({
      title: t.activo ? `¿Desactivar «${t.nombre}»?` : `¿Activar «${t.nombre}»?`,
      text: t.activo
        ? "Dejará de ofrecerse al registrar equipos nuevos. Los equipos que ya lo tienen lo conservan."
        : "Volverá a ofrecerse al registrar equipos.",
      confirmText: t.activo ? "Desactivar" : "Activar",
    }))
  )
    return;
  try {
    await configuracionService.cambiarTipoEquipoActivo(t.tipoEquipoId, !t.activo);
    emit("cambio");
    await cargar();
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
        v-model="nuevo"
        class="form-control"
        maxlength="100"
        placeholder="Nombre del tipo nuevo, por ejemplo Tableta"
        aria-label="Nombre del tipo de equipo nuevo"
      />
      <button class="btn btn-primary" :disabled="guardando || !nuevo.trim()">
        <Plus :size="15" /> Agregar tipo
      </button>
    </form>

    <div class="cfg-block-head">
      <div>
        <h3>{{ tipos.length }} tipos</h3>
        <p>{{ activos }} se ofrecen al registrar equipos.</p>
      </div>
      <label v-if="tipos.length > 8" class="buscador">
        <Search :size="14" />
        <input v-model="buscar" type="search" placeholder="Buscar" aria-label="Buscar tipo" />
      </label>
    </div>

    <div v-if="cargando" class="cfg-empty">Cargando…</div>
    <div v-else-if="!visibles.length" class="cfg-empty">
      {{ buscar ? "Ningún tipo coincide con la búsqueda." : "Todavía no hay tipos de equipo." }}
    </div>
    <ul v-else class="cfg-list">
      <li
        v-for="t in visibles"
        :key="t.tipoEquipoId"
        class="cfg-item"
        :class="{ 'is-inactive': !t.activo }"
      >
        <div class="cfg-item-main">
          <span class="cfg-item-name">{{ t.nombre }}</span>
          <span v-if="!t.activo" class="cfg-item-sub">No se ofrece en equipos nuevos</span>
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
  </div>
</template>

<style scoped>
.buscador {
  display: flex;
  align-items: center;
  gap: 6px;
  height: 34px;
  padding: 0 10px;
  border: 1px solid #d7dde7;
  border-radius: 8px;
  color: var(--muted);
}
.buscador input {
  width: 160px;
  border: 0;
  outline: 0;
  background: transparent;
}
.buscador:focus-within {
  border-color: #8fadbb;
}
</style>
