<script setup>
// "Descarte de equipos": los equipos físicamente en Tecnología (sin envío en curso), con las
// acciones de inventario por fila. El diálogo es el mismo de la ficha del equipo.
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { Ban, Eye, Info, RefreshCw, Undo2 } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import Pagination from "@/components/common/Pagination.vue";
import RetirarEquipoModal from "@/components/equipos/RetirarEquipoModal.vue";
import { equipoService } from "@/services/equipoService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { volverAPrimeraPagina } from "@/composables/useFiltroAvanzado";

const router = useRouter();
const ui = useUiStore();
const loading = ref(true);
const equipos = ref([]);
const types = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);
const filtro = ref("");

const columns = [
  { key: "tipo", label: "Equipo" },
  { key: "marcaModelo", label: "Marca / Modelo" },
  { key: "serial", label: "Serial" },
  { key: "activo", label: "Código activo" },
  { key: "filial", label: "Filial asignada" },
];

// La API manda los enums como texto (JsonStringEnumConverter); se acepta también el número.
const esActivo = (x) =>
  x.estadoInventario == null || x.estadoInventario === 1 || x.estadoInventario === "Activo";

const rows = computed(() =>
  equipos.value
    // El servidor ya excluye los descartados; por si acaso, aquí no se ofrecen acciones sobre ellos.
    .filter(esActivo)
    .map((x) => ({
      ...x,
      id: x.equipoId,
      tipo:
        types.value.find((t) => t.tipoEquipoId === x.tipoEquipoId)?.nombre ||
        `Tipo #${x.tipoEquipoId}`,
      marcaModelo: [x.marca, x.modelo].filter(Boolean).join(" / ") || "—",
      serial: x.numeroSerie || "—",
      activo: x.codigoActivo || "—",
      filial: x.ubicacionAsignadaNombre || "Sin filial",
      tieneFilial: x.ubicacionAsignadaId != null,
      sinValidarGlpi: x.validadoEnGlpi === false,
    })),
);

async function load() {
  loading.value = true;
  try {
    const pagina = await equipoService.list({
      page: page.value,
      pageSize,
      soloEnTecnologia: true,
      search: filtro.value.trim() || undefined,
    });
    equipos.value = filas(pagina);
    totalItems.value = aPagina(pagina).totalItems;
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar los equipos en Tecnología.", "error");
  } finally {
    loading.value = false;
  }
}

async function loadTypes() {
  try {
    types.value = await catalogoService.allTypes();
  } catch {
    // Sin catálogo la tabla sigue sirviendo: el tipo se muestra por su número.
  }
}

function buscar() {
  volverAPrimeraPagina(page, load);
}

// ── Quitar de la filial / Descartar ────────────────────────────────────────────────────────
const seleccionado = ref(null);
const accion = ref(null); // "quitar" | "baja" | null

function abrir(row, tipo) {
  seleccionado.value = row;
  accion.value = tipo;
}
function cerrar() {
  accion.value = null;
}

onMounted(() => {
  loadTypes();
  load();
});
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
</script>

<template>
  <div>
    <PageHeader
      title="Descarte de equipos"
      subtitle="Quitar equipos de su filial o descartarlos del inventario"
    >
      <button class="btn btn-ghost" type="button" :disabled="loading" @click="load">
        <RefreshCw :size="16" /> Actualizar
      </button>
    </PageHeader>

    <BaseCard>
      <p class="baja-nota">
        <Info :size="16" />
        Solo aparecen los equipos que están físicamente en Tecnología.
      </p>
    </BaseCard>

    <div class="simple-toolbar">
      <input
        v-model="filtro"
        class="form-control"
        placeholder="Buscar por serial, código de activo, marca o modelo"
        @keyup.enter="buscar"
      />
      <button class="btn btn-primary" type="button" :disabled="loading" @click="buscar">
        Buscar
      </button>
    </div>

    <BaseCard :padded="false">
      <div v-if="loading" class="page-loading">Cargando equipos en Tecnología…</div>
      <div v-else class="table-responsive">
        <EmptyState v-if="!rows.length" />
        <table v-else class="data-table">
          <thead>
            <tr>
              <th v-for="column in columns" :key="column.key">{{ column.label }}</th>
              <th class="actions-cell">Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in rows" :key="row.id">
              <td v-for="column in columns" :key="column.key" :data-label="column.label">
                <template v-if="column.key === 'filial'">
                  <span :class="{ 'sin-filial': !row.tieneFilial }">{{ row.filial }}</span>
                </template>
                <template v-else-if="column.key === 'marcaModelo'">
                  {{ row.marcaModelo
                  }}<span
                    v-if="row.sinValidarGlpi"
                    class="status-badge tone-warning sin-glpi"
                    title="El equipo no se ha validado contra el inventario de GLPI"
                    >Sin validar en GLPI</span
                  >
                </template>
                <span v-else>{{ row[column.key] ?? "—" }}</span>
              </td>
              <td class="actions-cell" data-label="Acciones">
                <div class="fila-acciones">
                  <button
                    v-if="row.tieneFilial"
                    class="btn btn-secondary fila-accion"
                    type="button"
                    @click="abrir(row, 'quitar')"
                  >
                    <Undo2 :size="14" /> Quitar de la filial
                  </button>
                  <button
                    class="btn btn-secondary fila-accion"
                    type="button"
                    @click="abrir(row, 'baja')"
                  >
                    <Ban :size="14" /> Descartar
                  </button>
                  <button
                    class="table-action"
                    type="button"
                    title="Ver ficha del equipo"
                    @click="router.push(`/equipos/${row.equipoId}`)"
                  >
                    <Eye :size="16" />
                  </button>
                </div>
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

    <RetirarEquipoModal
      :open="Boolean(accion)"
      :equipo="seleccionado"
      :accion="accion"
      @close="cerrar"
      @hecho="load"
    />
  </div>
</template>

<style scoped>
.baja-nota {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin: 0;
  color: var(--muted);
  line-height: 1.55;
}
.sin-filial {
  color: var(--muted);
  font-style: italic;
}
.sin-glpi {
  margin-left: 6px;
}
.fila-acciones {
  display: inline-flex;
  align-items: center;
  justify-content: flex-end;
  gap: 6px;
}
.fila-accion {
  min-height: 29px;
  padding: 0 10px;
  font-size: 12px;
}
.fila-acciones .table-action {
  margin-left: 0;
}
@media (max-width: 720px) {
  /* En tarjeta los dos botones con texto más el ojo no caben junto a la etiqueta. */
  .fila-acciones {
    flex-wrap: wrap;
    min-width: 0;
  }
  .fila-accion {
    min-height: 36px;
  }
  /* La etiqueta a la izquierda y el contenido agrupado a la derecha; un serial largo corta. */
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
