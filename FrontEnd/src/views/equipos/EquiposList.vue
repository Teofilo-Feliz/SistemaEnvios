<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { Eye, Plus, RefreshCw, Send } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import Pagination from "@/components/common/Pagination.vue";
import ModalCard from "@/components/common/ModalCard.vue";
import EquipoInfoCard from "@/components/equipos/EquipoInfoCard.vue";
import AsignarEquiposModal from "@/components/equipos/AsignarEquiposModal.vue";
import AdvancedFilter from "@/components/filters/AdvancedFilter.vue";
import { equipmentFilterFields } from "@/config/equipmentFilterFields";
import { equipoService } from "@/services/equipoService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import {
  ubicacionesParaFiltro,
  useFiltroAvanzado,
  volverAPrimeraPagina,
} from "@/composables/useFiltroAvanzado";
import { dondeEstaEquipo } from "@/utils/dondeEstaEquipo";
import { equipoEnTecnologia } from "@/utils/equipoEnTecnologia";

const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const loading = ref(true);
const equipment = ref([]);
const locations = ref([]);
const types = ref([]);
const page = ref(1);
const { buscar, limpiar, parametroFiltro } = useFiltroAvanzado({ page, cargar: () => load() });
const pageSize = 10;
// La misma pantalla es "Mis equipos" para la filial (/filial/equipos): todos los suyos, los del
// local y los que están fuera con caso abierto. No crea equipos ni abre la ficha completa, que
// viven en /equipos y su perfil no tiene.
const titulo = computed(() => (auth.esFilial ? "Mis equipos" : "Equipos"));
const subtitulo = computed(() =>
  auth.esFilial
    ? `Equipos de ${auth.filialNombre || "su filial"}: en el local y los que están fuera`
    : "Equipos registrados y asociados a envíos",
);
const totalItems = ref(0);

// El inventario lo gobierna Tecnología (mismo criterio que el menú): registrar y asignar a filial.
const puedeGestionar = computed(() => auth.can("equipos.gestionar"));

const columns = computed(() => [
  { key: "type", label: "Equipo" },
  { key: "brandModel", label: "Marca / Modelo" },
  { key: "serial", label: "Serial" },
  { key: "asset", label: "Código activo" },
  { key: "location", label: "Dónde está" },
  ...(auth.esFilial
    ? []
    : [
        { key: "filialAsignada", label: "Filial asignada" },
        { key: "estado", label: "Estado" },
      ]),
]);

// La API manda los enums como texto (JsonStringEnumConverter); se acepta también el número.
const esTipo = (x, numero, texto) => x?.tipo === numero || x?.tipo === texto;
const esActivo = (x) =>
  x.estadoInventario == null || x.estadoInventario === 1 || x.estadoInventario === "Activo";

const filialesCatalogo = computed(() =>
  locations.value
    .filter((x) => esTipo(x, 1, "Filial"))
    .sort((a, b) => a.nombre.localeCompare(b.nombre, "es")),
);

// Filtros del inventario: van aparte del filtro avanzado porque son parámetros propios de la
// consulta. "asignada": "" todas, "sin" sin filial, o el id de la filial.
const inventario = reactive({ asignada: "", soloEnTecnologia: false, incluirDadosDeBaja: false });
const parametrosInventario = () => {
  if (auth.esFilial) return {};
  return {
    ubicacionAsignadaId:
      inventario.asignada && inventario.asignada !== "sin"
        ? Number(inventario.asignada)
        : undefined,
    sinFilial: inventario.asignada === "sin" || undefined,
    soloEnTecnologia: inventario.soloEnTecnologia || undefined,
    incluirDadosDeBaja: inventario.incluirDadosDeBaja || undefined,
  };
};
// Otro filtro es otra lista: lo marcado fuera de ella ya no se ve, así que la selección se limpia.
watch(inventario, () => {
  limpiarSeleccion();
  volverAPrimeraPagina(page, load);
});

const sources = computed(() => ({
  // La filial filtra por su local o por Tecnología, donde están sus equipos que salieron.
  locations: ubicacionesParaFiltro(locations.value, auth, { incluirTecnologia: true }).map((x) => ({
    value: String(x.ubicacionId),
    label: x.nombre,
  })),
  types: types.value.map((x) => ({ value: String(x.tipoEquipoId), label: x.nombre })),
  dondeEsta: [
    { value: "enFilial", label: "En la filial" },
    { value: "fuera", label: "Fuera de la filial (en camino o en Tecnología)" },
  ],
}));

// Dónde está físicamente (helper compartido con la ficha, para que digan lo mismo). En la celda
// va la versión corta; el chofer y el envío se ven en la ficha.
const dondeEsta = (x) => dondeEstaEquipo(x, locations.value).celda;

// Se puede asignar si está activo y físicamente en Tecnología, sin moverse en un envío: la misma
// regla del backend (soloEnTecnologia), compartida con la ficha. Si algo cambió entre tanto, el
// backend lo rechaza y su mensaje se muestra tal cual.
function seleccionable(x) {
  return esActivo(x) && equipoEnTecnologia(x, locations.value);
}

const rows = computed(() =>
  equipment.value.map((x) => ({
    ...x,
    id: x.equipoId,
    type:
      types.value.find((t) => t.tipoEquipoId === x.tipoEquipoId)?.nombre ||
      `Tipo #${x.tipoEquipoId}`,
    // Igual que el encabezado de la columna: "Dell / Latitude 5440" (sin uno de los dos, solo el otro).
    brandModel: [x.marca, x.modelo].filter(Boolean).join(" / ") || "—",
    serial: x.numeroSerie || "—",
    asset: x.codigoActivo || "—",
    location: dondeEsta(x),
    filialAsignada: x.ubicacionAsignadaNombre || "Sin filial",
    dadoDeBaja: !esActivo(x),
    sinValidarGlpi: x.validadoEnGlpi === false,
    seleccionable: puedeGestionar.value && seleccionable(x),
  })),
);

// La selección sobrevive al cambio de página: se guarda el equipo completo, que el modal necesita.
const seleccion = ref(new Map());
const seleccionados = computed(() => [...seleccion.value.values()]);
const filasSeleccionables = computed(() => rows.value.filter((x) => x.seleccionable));
const todasMarcadas = computed(
  () =>
    filasSeleccionables.value.length > 0 &&
    filasSeleccionables.value.every((x) => seleccion.value.has(x.equipoId)),
);

function alternar(row) {
  const nueva = new Map(seleccion.value);
  if (nueva.has(row.equipoId)) nueva.delete(row.equipoId);
  else nueva.set(row.equipoId, row);
  seleccion.value = nueva;
}
function alternarPagina() {
  const nueva = new Map(seleccion.value);
  const marcar = !todasMarcadas.value;
  for (const row of filasSeleccionables.value) {
    if (marcar) nueva.set(row.equipoId, row);
    else nueva.delete(row.equipoId);
  }
  seleccion.value = nueva;
}

function limpiarSeleccion() {
  seleccion.value = new Map();
}
function quitarDeSeleccion(equipoId) {
  const nueva = new Map(seleccion.value);
  nueva.delete(equipoId);
  seleccion.value = nueva;
  if (!nueva.size) asignando.value = false;
}

// Al recargar, lo marcado que está en la página se pone al día con los datos nuevos, y lo que ya
// no se puede asignar (salió en un envío, se descartó…) se desmarca: mandarlo haría que el
// backend rechazara toda la asignación.
function revisarSeleccion() {
  if (!seleccion.value.size) return;
  const nueva = new Map(seleccion.value);
  for (const row of rows.value) {
    if (!nueva.has(row.equipoId)) continue;
    if (row.seleccionable) nueva.set(row.equipoId, row);
    else nueva.delete(row.equipoId);
  }
  seleccion.value = nueva;
}

const asignando = ref(false);
function onAsignado() {
  limpiarSeleccion();
  load();
}

async function load() {
  loading.value = true;
  try {
    const [equipos, ubicaciones, tipos] = await Promise.all([
      // El inventario son 34 filiales por todos sus equipos: se filtra y pagina en el servidor.
      // Una filial ve aquí también sus equipos que están fuera (caso abierto), para poder
      // filtrarlos por "Dónde está". Armar un envío no los pide: solo se manda lo que está ahí.
      equipoService.list({
        page: page.value,
        pageSize,
        incluirFueraDeFilial: auth.esFilial || undefined,
        ...parametrosInventario(),
        ...parametroFiltro(),
      }),
      catalogoService.allLocations(),
      catalogoService.allTypes(),
    ]);
    equipment.value = filas(equipos);
    totalItems.value = aPagina(equipos).totalItems;
    locations.value = ubicaciones;
    types.value = tipos;
    revisarSeleccion();
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar los equipos.", "error");
  } finally {
    loading.value = false;
  }
}

onMounted(load);
watch(page, load);

// La página ya trae todos los campos del equipo, así que el popup no necesita otra consulta.
const selectedId = ref(null);
const selected = computed(
  () => equipment.value.find((x) => x.equipoId === selectedId.value) || null,
);
const selectedType = computed(
  () =>
    types.value.find((x) => x.tipoEquipoId === selected.value?.tipoEquipoId)?.nombre || "Equipo",
);
</script>

<template>
  <div>
    <PageHeader :title="titulo" :subtitle="subtitulo">
      <button
        v-if="puedeGestionar"
        class="btn btn-secondary"
        type="button"
        :disabled="!seleccionados.length"
        :title="
          seleccionados.length
            ? 'Asignar los equipos marcados a una filial'
            : 'Marque equipos que estén en Tecnología'
        "
        @click="asignando = true"
      >
        <Send :size="16" /> Asignar a filial ({{ seleccionados.length }})
      </button>
      <button
        v-if="puedeGestionar && seleccionados.length"
        class="btn btn-ghost"
        type="button"
        @click="limpiarSeleccion"
      >
        Limpiar selección
      </button>
      <RouterLink v-if="puedeGestionar" class="btn btn-primary" to="/equipos/nuevo"
        ><Plus :size="16" /> Registrar equipo</RouterLink
      >
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="16" /> Actualizar
      </button>
    </PageHeader>
    <AdvancedFilter
      :fields="equipmentFilterFields"
      :sources="sources"
      :loading="loading"
      @search="buscar"
      @clear="limpiar"
    />
    <div v-if="!auth.esFilial" class="simple-toolbar inventario-filtros">
      <select v-model="inventario.asignada" class="form-control" aria-label="Filial asignada">
        <option value="">Todas las filiales asignadas</option>
        <option value="sin">Sin filial</option>
        <option v-for="f in filialesCatalogo" :key="f.ubicacionId" :value="String(f.ubicacionId)">
          {{ f.nombre }}
        </option>
      </select>
      <label
        ><input v-model="inventario.soloEnTecnologia" type="checkbox" /> Solo en Tecnología</label
      >
      <label
        ><input v-model="inventario.incluirDadosDeBaja" type="checkbox" /> Incluir
        descartados</label
      >
    </div>
    <BaseCard :padded="false">
      <div v-if="loading" class="page-loading">Cargando equipos…</div>
      <div v-else class="table-responsive">
        <EmptyState v-if="!rows.length" />
        <table v-else class="data-table">
          <thead>
            <tr>
              <th v-if="puedeGestionar" class="seleccion-cell">
                <input
                  type="checkbox"
                  aria-label="Marcar los equipos asignables de esta página"
                  :checked="todasMarcadas"
                  :disabled="!filasSeleccionables.length"
                  @change="alternarPagina"
                />
              </th>
              <th v-for="column in columns" :key="column.key">{{ column.label }}</th>
              <th class="actions-cell">Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in rows" :key="row.id" :class="{ 'equipo-baja': row.dadoDeBaja }">
              <td v-if="puedeGestionar" class="seleccion-cell" data-label="Asignar">
                <input
                  type="checkbox"
                  :aria-label="`Marcar ${row.brandModel}`"
                  :checked="seleccion.has(row.equipoId)"
                  :disabled="!row.seleccionable && !seleccion.has(row.equipoId)"
                  :title="
                    row.seleccionable
                      ? 'Marcar para asignar a filial'
                      : 'Solo se asignan equipos activos que están en Tecnología'
                  "
                  @change="alternar(row)"
                />
              </td>
              <td v-for="column in columns" :key="column.key" :data-label="column.label">
                <template v-if="column.key === 'estado'">
                  <span
                    class="status-badge"
                    :class="row.dadoDeBaja ? 'tone-neutral' : 'tone-success'"
                    >{{ row.dadoDeBaja ? "Descartado" : "Activo" }}</span
                  ><span
                    v-if="row.sinValidarGlpi"
                    class="status-badge tone-warning sin-glpi"
                    title="El equipo no se ha validado contra el inventario de GLPI"
                    >Sin validar en GLPI</span
                  >
                </template>
                <span
                  v-else-if="column.key === 'filialAsignada'"
                  :class="{ 'sin-filial': !row.ubicacionAsignadaNombre }"
                  >{{ row.filialAsignada }}</span
                >
                <span v-else>{{ row[column.key] ?? "—" }}</span>
              </td>
              <td class="actions-cell" data-label="Acciones">
                <button class="table-action" title="Ver detalle" @click="selectedId = row.id">
                  <Eye :size="16" />
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </BaseCard>
    <ModalCard
      :open="Boolean(selected)"
      :eyebrow="selectedType"
      :title="selected ? `${selected.marca} ${selected.modelo}` : ''"
      @close="selectedId = null"
    >
      <EquipoInfoCard v-if="selected" :equipo="selected" :types="types" :locations="locations" />
      <template v-if="!auth.esFilial" #footer>
        <button
          class="btn btn-ghost"
          type="button"
          @click="router.push(`/equipos/${selected.equipoId}`)"
        >
          Abrir ficha completa
        </button>
      </template>
    </ModalCard>
    <AsignarEquiposModal
      v-if="puedeGestionar"
      :open="asignando"
      :equipos="seleccionados"
      @close="asignando = false"
      @asignado="onAsignado"
      @quitar="quitarDeSeleccion"
    />
  </div>
</template>

<style scoped>
.inventario-filtros {
  align-items: center;
  flex-wrap: wrap;
}
.inventario-filtros label {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 13px;
  white-space: nowrap;
}
.seleccion-cell {
  width: 36px;
}
/* Descartado: sigue en la lista (si se piden) pero atenuado. */
.equipo-baja td {
  opacity: 0.55;
}
.sin-glpi {
  margin-left: 6px;
}
.sin-filial {
  color: var(--muted);
}
@media (max-width: 720px) {
  /* En tarjetas cada celda ocupa la fila: los 36px dejaban la de "Asignar" encogida. */
  .seleccion-cell {
    width: 100%;
  }
  .seleccion-cell input {
    width: 20px;
    height: 20px;
  }
  .inventario-filtros label {
    white-space: normal;
  }
  /* En tarjeta: la etiqueta a la izquierda y el contenido (p. ej. dos insignias) agrupado a la
     derecha; un serial largo corta en vez de ensanchar la tarjeta. */
  .data-table td {
    flex-wrap: wrap;
    gap: 4px 6px;
    overflow-wrap: anywhere;
  }
  .data-table td::before {
    margin-right: auto;
  }
}
</style>
