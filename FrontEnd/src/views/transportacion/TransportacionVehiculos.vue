<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { Plus, RefreshCw, Search } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import PageHeader from "@/components/common/PageHeader.vue";
import Pagination from "@/components/common/Pagination.vue";
import VehiculoFormulario from "@/components/transportes/VehiculoFormulario.vue";
import { vehiculoService } from "@/services/vehiculoService";
import { aPagina } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";
import { colorVehiculo, tipoVehiculo } from "@/utils/vehiculos";

// Vehículos de la institución en tarjetas. Se deshabilitan, nunca se borran.
const ui = useUiStore();
const pageSize = 12; // Cabe completo en 3, 2 y 1 columnas.
const vehiculos = ref([]);
const total = ref(0);
const page = ref(1);
const conteos = ref({ todos: 0, activos: 0, inactivos: 0 });
const busqueda = ref("");
const activo = ref(null);
const cargando = ref(true);
const formularioAbierto = ref(false);
const enEdicion = ref(null);

const filtros = computed(() => [
  { activo: null, texto: "Todos", conteo: conteos.value.todos },
  { activo: true, texto: "Activos", conteo: conteos.value.activos },
  { activo: false, texto: "Inactivos", conteo: conteos.value.inactivos },
]);

// Solo cuenta la última respuesta: una búsqueda lenta no pisa a la que se escribió después.
let consulta = 0;
async function cargar() {
  const actual = ++consulta;
  cargando.value = true;
  try {
    const { data } = await vehiculoService.listar({
      search: busqueda.value.trim() || undefined,
      activo: activo.value ?? undefined,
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
    vehiculos.value = pagina.items;
    total.value = pagina.totalItems;
    if (data?.conteos) conteos.value = data.conteos;
  } catch (e) {
    if (actual === consulta)
      ui.notify(e.userMessage || "No fue posible cargar los vehículos.", "error");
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
watch(activo, irAPrimeraPagina);
watch(page, cargar);
onMounted(cargar);
onBeforeUnmount(() => clearTimeout(espera));

function abrirFormulario(vehiculo = null) {
  enEdicion.value = vehiculo;
  formularioAbierto.value = true;
}
function cerrarFormulario() {
  formularioAbierto.value = false;
  enEdicion.value = null;
}
async function alGuardar() {
  cerrarFormulario();
  ui.notify("Vehículo guardado.");
  await cargar();
}

// La tarjeta toma el color del vehículo cuando su nombre se reconoce; si no, queda con el azul
// institucional. Deshabilitado sigue en gris, pero el puntito conserva el color real.
function estiloColor(v) {
  const c = colorVehiculo(v.color);
  if (!c) return {};
  const punto = { "--punto": c.tono };
  if (!v.activo) return punto;
  return {
    ...punto,
    "--tono": c.tono,
    "--tono-suave": `color-mix(in srgb, ${c.tono} 16%, #fff)`,
    // Sobre un color claro (blanco, amarillo, plata) el ícono blanco no se lee.
    "--tinta": c.claro ? "var(--ink)" : "#fff",
  };
}

async function cambiarActivo(v) {
  if (
    !(await confirmAction({
      title: `${v.activo ? "Deshabilitar" : "Habilitar"} vehículo`,
      text: `¿Deseas cambiar el estado del vehículo ${v.placa}?`,
      confirmText: v.activo ? "Deshabilitar" : "Habilitar",
    }))
  )
    return;
  try {
    await vehiculoService.cambiarActivo(v.vehiculoId, !v.activo);
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el estado.", "error");
  }
}
</script>

<template>
  <div>
    <PageHeader title="Transporte" subtitle="Vehículos de la institución"
      ><button class="btn btn-secondary" @click="cargar()">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <BaseCard title="Vehículos">
      <div class="barra">
        <label class="filter-search buscador">
          <Search :size="16" aria-hidden="true" />
          <span class="sr-only">Buscar vehículo</span>
          <input v-model="busqueda" type="search" placeholder="Buscar por placa, marca o modelo…" />
        </label>
        <button type="button" class="btn btn-primary" @click="abrirFormulario()">
          <Plus :size="16" /> Agregar vehículo
        </button>
      </div>
      <div class="chips" role="group" aria-label="Filtrar por estado">
        <button
          v-for="f in filtros"
          :key="f.texto"
          type="button"
          class="chip"
          :class="{ activo: activo === f.activo }"
          :aria-pressed="activo === f.activo"
          @click="activo = f.activo"
        >
          {{ f.texto }} <b>{{ f.conteo }}</b>
        </button>
      </div>

      <div v-if="cargando && !vehiculos.length" class="loading-state">Cargando…</div>
      <div v-else-if="!vehiculos.length" class="empty-state">
        {{
          busqueda.trim() || activo !== null
            ? "No hay vehículos que coincidan con la búsqueda."
            : "Aún no hay vehículos registrados."
        }}
      </div>
      <div v-else class="tarjetas" :aria-busy="cargando">
        <article
          v-for="v in vehiculos"
          :key="v.vehiculoId"
          class="tarjeta"
          :class="{ inactivo: !v.activo }"
          :style="estiloColor(v)"
        >
          <div class="cabeza">
            <span class="icono" aria-hidden="true">
              <component :is="tipoVehiculo(v.tipo).icono" :size="20" />
            </span>
            <div>
              <strong class="placa">{{ v.placa }}</strong>
              <span class="marca">{{ v.marca }} {{ v.modelo }}</span>
            </div>
          </div>
          <div class="dato">
            <span>{{ tipoVehiculo(v.tipo).texto }}</span>
            <span class="color"><i class="punto" aria-hidden="true"></i>{{ v.color }}</span>
            <span v-if="!v.activo" class="status-badge tone-neutral">Inactivo</span>
          </div>
          <div class="acciones">
            <button type="button" class="btn btn-secondary" @click="abrirFormulario(v)">
              Editar
            </button>
            <button type="button" class="btn btn-secondary" @click="cambiarActivo(v)">
              {{ v.activo ? "Deshabilitar" : "Habilitar" }}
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

      <VehiculoFormulario
        v-if="formularioAbierto"
        :vehiculo="enEdicion"
        @guardado="alGuardar"
        @cerrar="cerrarFormulario"
      />
    </BaseCard>
  </div>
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
/* Por defecto, el azul pizarra institucional, como Filiales y Choferes. Si el color del vehículo
   se reconoce, estiloColor() lo sustituye por la pintura del vehículo. Deshabilitado, gris. */
.tarjeta {
  --tono: var(--nav);
  --tono-suave: #e6eef2;
  border-left: 4px solid var(--tono);
  background: linear-gradient(135deg, var(--tono-suave) 0, #fff 55%);
}
.tarjeta.inactivo {
  --tono: #58677d;
  --tono-suave: #edf1f5;
  opacity: 0.7;
}
.cabeza {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}
.cabeza > div {
  display: grid;
  min-width: 0;
  overflow-wrap: anywhere;
}
.icono {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border-radius: 50%;
  background: var(--tono);
  color: var(--tinta, #fff);
  box-shadow: 0 0 0 4px var(--tono-suave);
}
.placa {
  font-size: 18px;
  letter-spacing: 0.04em;
  color: var(--ink);
}
.marca {
  color: var(--muted);
  font-size: 13px;
}
.dato {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 12px;
  padding-top: 7px;
  border-top: 1px solid color-mix(in srgb, var(--tono) 18%, #fff);
  color: var(--ink);
  font-size: 12px;
}
.color {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  overflow-wrap: anywhere;
}
/* Muestra del color del vehículo; blanco con borde si el nombre no se reconoce. */
.punto {
  flex: none;
  width: 10px;
  height: 10px;
  border: 1px solid var(--border);
  border-radius: 50%;
  background: var(--punto, #fff);
}
.status-badge {
  white-space: normal;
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
