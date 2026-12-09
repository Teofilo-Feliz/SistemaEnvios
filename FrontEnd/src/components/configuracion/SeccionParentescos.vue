<script setup>
import { computed, onMounted, ref } from "vue";
import { Pencil, Plus, Search } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { parentescoService } from "@/services/parentescoService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";
import { pedirNombre } from "./pedirNombre";

/**
 * Parentescos que se eligen en el transporte privado (Padre, Madre, Tutor…). No se borran: el envío
 * guarda el texto, así que renombrar o desactivar uno no cambia los envíos ya registrados. Uno
 * inactivo deja de ofrecerse en los envíos nuevos; el que ya lo tiene lo conserva.
 */
const LARGO = 50; // Igual que el parentesco guardado en el envío.
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const parentescos = ref([]);
const cargando = ref(true);
const nuevo = ref("");
const buscar = ref("");
const guardando = ref(false);

// El catálogo es corto: se trae completo, en su orden, y se filtra aquí.
const visibles = computed(() => {
  const termino = buscar.value.trim().toLowerCase();
  return termino
    ? parentescos.value.filter((p) => p.nombre.toLowerCase().includes(termino))
    : parentescos.value;
});
const activos = computed(() => parentescos.value.filter((p) => p.activo).length);

async function cargar() {
  cargando.value = true;
  try {
    parentescos.value = (await parentescoService.listar()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los parentescos.", "error");
  } finally {
    cargando.value = false;
  }
}

async function crear() {
  const nombre = nuevo.value.trim();
  if (!nombre) return;
  if (
    !(await confirmAction({
      title: "¿Agregar este parentesco?",
      text: `«${nombre}» se podrá elegir en el transporte privado, al final de la lista.`,
      confirmText: "Agregar",
    }))
  )
    return;
  guardando.value = true;
  try {
    await parentescoService.crear(nombre);
    nuevo.value = "";
    ui.notify(`«${nombre}» agregado.`, "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible agregar el parentesco.", "error");
  } finally {
    guardando.value = false;
  }
}

async function renombrar(p) {
  const nombre = await pedirNombre({
    title: "Cambiar nombre",
    actual: p.nombre,
    maximo: LARGO,
    ayuda: "Los envíos ya registrados conservan el nombre anterior.",
  });
  if (!nombre) return;
  try {
    await parentescoService.renombrar(p.parentescoId, nombre);
    ui.notify("Nombre cambiado.", "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el nombre.", "error");
  }
}

async function alternar(p) {
  if (
    !(await confirmAction({
      title: p.activo ? `¿Desactivar «${p.nombre}»?` : `¿Activar «${p.nombre}»?`,
      text: p.activo
        ? "Dejará de ofrecerse en los envíos nuevos. Los envíos que ya lo tienen lo conservan."
        : "Volverá a ofrecerse en el transporte privado.",
      confirmText: p.activo ? "Desactivar" : "Activar",
    }))
  )
    return;
  try {
    await parentescoService.cambiarActivo(p.parentescoId, !p.activo);
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el parentesco.", "error");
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
        :maxlength="LARGO"
        placeholder="Parentesco nuevo, por ejemplo Abuelo/a"
        aria-label="Nombre del parentesco nuevo"
      />
      <button class="btn btn-primary" :disabled="guardando || !nuevo.trim()">
        <Plus :size="15" /> Agregar parentesco
      </button>
    </form>

    <div class="cfg-block-head">
      <div>
        <h3>{{ parentescos.length }} parentescos</h3>
        <p>{{ activos }} se ofrecen en el transporte privado.</p>
      </div>
      <label v-if="parentescos.length > 8" class="buscador">
        <Search :size="14" />
        <input v-model="buscar" type="search" placeholder="Buscar" aria-label="Buscar parentesco" />
      </label>
    </div>

    <div v-if="cargando" class="cfg-empty">Cargando…</div>
    <div v-else-if="!visibles.length" class="cfg-empty">
      {{ buscar ? "Ningún parentesco coincide con la búsqueda." : "Todavía no hay parentescos." }}
    </div>
    <ul v-else class="cfg-list">
      <li
        v-for="p in visibles"
        :key="p.parentescoId"
        class="cfg-item"
        :class="{ 'is-inactive': !p.activo }"
      >
        <div class="cfg-item-main">
          <span class="cfg-item-name">{{ p.nombre }}</span>
          <span v-if="!p.activo" class="cfg-item-sub">No se ofrece en envíos nuevos</span>
        </div>
        <button
          type="button"
          class="cfg-icon-btn"
          :title="`Cambiar nombre de ${p.nombre}`"
          :aria-label="`Cambiar nombre de ${p.nombre}`"
          @click="renombrar(p)"
        >
          <Pencil :size="15" />
        </button>
        <Interruptor
          pequeno
          :activo="p.activo"
          :etiqueta="`${p.nombre} activo`"
          @alternar="alternar(p)"
        />
      </li>
    </ul>
  </div>
</template>

<style scoped>
/* Mismo buscador que Tipos de equipo. */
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
