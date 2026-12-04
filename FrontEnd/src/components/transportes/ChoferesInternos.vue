<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { Plus, Search } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import Pagination from "@/components/common/Pagination.vue";
import ChoferFormulario from "@/components/transportes/ChoferFormulario.vue";
import { catalogoService } from "@/services/catalogoService";
import { aPagina } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";

// Choferes internos en tarjetas. El vínculo con su usuario de LogiTrack lo hace el sistema con
// el código de empleado de AuthManager; aquí solo se ve en qué quedó y se corrige el código.
const ui = useUiStore();
const pageSize = 12; // Cabe completo en 3, 2 y 1 columnas.
const choferes = ref([]);
const total = ref(0);
const page = ref(1);
const conteos = ref({ todos: 0, vinculados: 0, esperando: 0, conflicto: 0, inactivos: 0 });
const busqueda = ref("");
const estado = ref(null);
const cargando = ref(true);
const formularioAbierto = ref(false);
const enEdicion = ref(null);

const filtros = computed(() => [
  { estado: null, texto: "Todos", conteo: conteos.value.todos },
  { estado: "Vinculado", texto: "Vinculados", conteo: conteos.value.vinculados },
  { estado: "Esperando", texto: "Esperando inicio de sesión", conteo: conteos.value.esperando },
  { estado: "Conflicto", texto: "Conflicto", conteo: conteos.value.conflicto },
  { estado: "Inactivo", texto: "Inactivos", conteo: conteos.value.inactivos },
]);

const ETIQUETAS = {
  Vinculado: { texto: "Vinculado", clase: "tone-success" },
  Esperando: { texto: "Esperando inicio de sesión", clase: "tone-warning" },
  Conflicto: { texto: "Conflicto", clase: "estado-conflicto" },
  Inactivo: { texto: "Inactivo", clase: "tone-neutral" },
};
const etiqueta = (c) => ETIQUETAS[c.estado] ?? ETIQUETAS.Inactivo;

/** Iniciales de las dos primeras palabras del nombre. */
function iniciales(nombre) {
  return (nombre ?? "")
    .trim()
    .split(/\s+/)
    .slice(0, 2)
    .map((p) => p.charAt(0))
    .join("")
    .toUpperCase();
}

// Solo cuenta la última respuesta: una búsqueda lenta no pisa a la que se escribió después.
let consulta = 0;
async function cargar() {
  const actual = ++consulta;
  cargando.value = true;
  try {
    const { data } = await catalogoService.manageInternalDrivers({
      search: busqueda.value.trim() || undefined,
      estado: estado.value ?? undefined,
      page: page.value,
      pageSize,
    });
    if (actual !== consulta) return;
    const pagina = aPagina({ data: data?.pagina });
    // Deshabilitar el último de la página con un filtro activo la deja vacía: se va a la última.
    if (!pagina.items.length && page.value > 1 && pagina.totalPages > 0) {
      page.value = pagina.totalPages;
      return;
    }
    choferes.value = pagina.items;
    total.value = pagina.totalItems;
    if (data?.conteos) conteos.value = data.conteos;
  } catch (e) {
    if (actual === consulta)
      ui.notify(e.userMessage || "No fue posible cargar los choferes.", "error");
  } finally {
    if (actual === consulta) cargando.value = false;
  }
}

// Cambiar de filtro o de búsqueda vuelve a la primera página; si ya estaba en ella, recarga.
function irAPrimeraPagina() {
  if (page.value === 1) cargar();
  else page.value = 1;
}

let espera;
watch(busqueda, () => {
  clearTimeout(espera);
  espera = setTimeout(irAPrimeraPagina, 300);
});
watch(estado, irAPrimeraPagina);
watch(page, cargar);
onMounted(cargar);
onBeforeUnmount(() => clearTimeout(espera));

function abrirFormulario(chofer = null) {
  enEdicion.value = chofer;
  formularioAbierto.value = true;
}
function cerrarFormulario() {
  formularioAbierto.value = false;
  enEdicion.value = null;
}
async function alGuardar(resultado) {
  cerrarFormulario();
  ui.notify(
    resultado?.vinculado
      ? `Chofer guardado y vinculado a ${resultado.nombreUsuario}${resultado.correoUsuario ? ` (${resultado.correoUsuario})` : ""}.`
      : "Chofer guardado. Esperando su primer inicio de sesión.",
  );
  await cargar();
}

async function cambiarActivo(c) {
  if (
    !(await confirmAction({
      title: `${c.activo ? "Deshabilitar" : "Habilitar"} chofer`,
      text: `¿Deseas cambiar el estado de ${c.nombreCompleto}?`,
      confirmText: c.activo ? "Deshabilitar" : "Habilitar",
    }))
  )
    return;
  try {
    await catalogoService.toggleInternalDriver(c.choferInternoId, !c.activo);
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el estado.", "error");
  }
}

defineExpose({ cargar });
</script>

<template>
  <BaseCard title="Choferes internos">
    <div class="barra">
      <label class="filter-search buscador">
        <Search :size="16" aria-hidden="true" />
        <span class="sr-only">Buscar chofer</span>
        <input v-model="busqueda" type="search" placeholder="Buscar por nombre o código…" />
      </label>
      <button type="button" class="btn btn-primary" @click="abrirFormulario()">
        <Plus :size="16" /> Agregar chofer
      </button>
    </div>
    <div class="chips" role="group" aria-label="Filtrar por estado">
      <button
        v-for="f in filtros"
        :key="f.texto"
        type="button"
        class="chip"
        :class="{ activo: estado === f.estado }"
        :aria-pressed="estado === f.estado"
        @click="estado = f.estado"
      >
        {{ f.texto }} <b>{{ f.conteo }}</b>
      </button>
    </div>

    <div v-if="cargando && !choferes.length" class="loading-state">Cargando…</div>
    <div v-else-if="!choferes.length" class="empty-state">
      {{
        busqueda.trim() || estado
          ? "No hay choferes que coincidan con la búsqueda."
          : "Aún no hay choferes registrados."
      }}
    </div>
    <div v-else class="tarjetas" :aria-busy="cargando">
      <article
        v-for="c in choferes"
        :key="c.choferInternoId"
        class="tarjeta"
        :class="{ inactivo: !c.activo, conflicto: c.estado === 'Conflicto' }"
      >
        <div class="cabeza">
          <span class="iniciales" aria-hidden="true">{{ iniciales(c.nombreCompleto) }}</span>
          <div>
            <strong>{{ c.nombreCompleto }}</strong>
            <small>Código {{ c.numeroEmpleado }}</small>
          </div>
        </div>
        <span class="status-badge" :class="etiqueta(c).clase">{{ etiqueta(c).texto }}</span>
        <div v-if="c.estado === 'Vinculado'" class="dato">
          {{ c.correoUsuario || c.nombreUsuario }}
          <small v-if="c.posicionUsuario">Posición: {{ c.posicionUsuario }}</small>
        </div>
        <div v-else-if="c.estado === 'Esperando'" class="dato">
          Se vinculará solo cuando entre a LogiTrack con su usuario.
        </div>
        <div v-else-if="c.estado === 'Conflicto'" class="dato">{{ c.motivoConflicto }}</div>
        <div v-else-if="c.correoUsuario || c.nombreUsuario" class="dato">
          {{ c.correoUsuario || c.nombreUsuario }}
        </div>
        <div class="acciones">
          <button type="button" class="btn btn-secondary" @click="abrirFormulario(c)">
            Editar
          </button>
          <button type="button" class="btn btn-secondary" @click="cambiarActivo(c)">
            {{ c.activo ? "Deshabilitar" : "Habilitar" }}
          </button>
        </div>
      </article>
    </div>
    <Pagination
      v-if="total > 0"
      :page="page"
      :total="total"
      :page-size="pageSize"
      @update:page="page = $event"
    />

    <ChoferFormulario
      v-if="formularioAbierto"
      :chofer="enEdicion"
      @guardado="alGuardar"
      @cerrar="cerrarFormulario"
    />
  </BaseCard>
</template>

<style scoped>
.barra {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
}
.buscador {
  flex: 1;
  min-width: 180px;
  height: 36px;
  background: #fff;
}
.buscador input {
  height: 34px;
  outline: none;
  background: transparent;
  color: var(--ink);
}
.chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-bottom: 12px;
}
.chip {
  border: 1px solid var(--border);
  border-radius: 999px;
  padding: 3px 10px;
  background: #fff;
  color: var(--ink);
  font-size: 12px;
}
.chip b {
  font-weight: 700;
}
.chip:hover:not(.activo) {
  background: #eef2f4;
}
.chip.activo {
  background: var(--primary);
  border-color: var(--primary);
  color: #fff;
}
.chip:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.tarjetas {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}
.tarjeta {
  display: grid;
  align-content: start;
  gap: 8px;
  padding: 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: #fff;
}
/* Mismo color que las tarjetas de Filiales, de la paleta institucional: azul pizarra del menú.
   El conflicto toma el rojo de avisos que ya lleva su etiqueta; deshabilitado pasa a gris. */
.tarjeta {
  --tono: var(--nav);
  --tono-suave: #e6eef2;
  border-left: 4px solid var(--tono);
  background: linear-gradient(135deg, var(--tono-suave) 0, #fff 55%);
}
.tarjeta.conflicto {
  --tono: #cf4c55;
  --tono-suave: #fdecea;
}
.tarjeta.inactivo {
  --tono: #58677d;
  --tono-suave: #edf1f5;
  opacity: 0.7;
}
.cabeza {
  display: flex;
  align-items: center;
  gap: 9px;
  min-width: 0;
}
.cabeza > div {
  min-width: 0;
  overflow-wrap: anywhere;
}
.iniciales {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 36px;
  height: 36px;
  border-radius: 50%;
  background: var(--tono);
  color: #fff;
  font-weight: 700;
  box-shadow: 0 0 0 4px var(--tono-suave);
}
.tarjeta small {
  display: block;
  color: var(--muted);
  font-size: 12px;
}
.status-badge {
  justify-self: start;
  white-space: normal;
}
/* El tono de la paleta para danger es un rojo lleno; la etiqueta lleva el rojo de avisos sobre
   su fondo claro, igual que las demás etiquetas de estado. */
.estado-conflicto {
  background: #fdecea;
  color: #cf4c55;
}
.dato {
  padding-top: 7px;
  border-top: 1px solid color-mix(in srgb, var(--tono) 18%, #fff);
  color: var(--ink);
  font-size: 12px;
  overflow-wrap: anywhere;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.acciones .btn {
  min-height: 30px;
  padding: 0 10px;
  font-size: 12px;
}
.pagination {
  margin-top: 12px;
}
@media (max-width: 1023px) {
  .tarjetas {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
@media (max-width: 599px) {
  .tarjetas {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
