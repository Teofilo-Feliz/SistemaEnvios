<script setup>
// "Equipos en Tecnología": el inventario que está físicamente en Tecnología y sin envío en curso.
// Solo consulta; las acciones de inventario están en la ficha y en "Descarte de equipos".
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { Eye, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import Pagination from "@/components/common/Pagination.vue";
import { equipoService } from "@/services/equipoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { volverAPrimeraPagina } from "@/composables/useFiltroAvanzado";

const router = useRouter();
const ui = useUiStore();
const loading = ref(true);
const equipos = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);
const filtro = ref("");

const columns = [
  { key: "equipo", label: "Equipo" },
  { key: "serialActivo", label: "Serial / Activo" },
  { key: "filial", label: "Filial asignada" },
];

const rows = computed(() =>
  equipos.value.map((x) => ({
    id: x.equipoId,
    equipo: `${x.marca} ${x.modelo}`,
    serialActivo: [x.numeroSerie, x.codigoActivo].filter(Boolean).join(" / ") || "—",
    filial: x.ubicacionAsignadaNombre || "Sin filial",
    tieneFilial: Boolean(x.ubicacionAsignadaNombre),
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
    equipos.value = [];
    ui.notify(error.userMessage || "No fue posible cargar los equipos en Tecnología.", "error");
  } finally {
    loading.value = false;
  }
}

function buscar() {
  volverAPrimeraPagina(page, load);
}

function verFicha(row) {
  router.push(`/equipos/${row.id}`);
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
</script>

<template>
  <div>
    <PageHeader
      title="Equipos en Tecnología"
      subtitle="Equipos que están físicamente en Tecnología"
    >
      <button class="btn btn-ghost" type="button" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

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

    <BaseCard title="Equipos en Tecnología" :padded="false">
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
            <tr v-for="row in rows" :key="row.id" class="fila-equipo" @click="verFicha(row)">
              <td v-for="column in columns" :key="column.key" :data-label="column.label">
                <template v-if="column.key === 'filial'">
                  <span :class="{ 'sin-filial': !row.tieneFilial }">{{ row.filial }}</span>
                </template>
                <template v-else-if="column.key === 'equipo'">
                  {{ row.equipo
                  }}<span
                    v-if="row.sinValidarGlpi"
                    class="status-badge tone-warning sin-glpi"
                    title="El equipo no se ha validado contra el inventario de GLPI"
                    >Sin validar en GLPI</span
                  >
                </template>
                <span v-else>{{ row[column.key] }}</span>
              </td>
              <td class="actions-cell" data-label="Acciones">
                <button
                  class="table-action"
                  type="button"
                  title="Ver ficha del equipo"
                  @click.stop="verFicha(row)"
                >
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
  </div>
</template>

<style scoped>
.fila-equipo {
  cursor: pointer;
}
.sin-filial {
  color: var(--muted);
  font-style: italic;
}
.sin-glpi {
  margin-left: 6px;
}
@media (max-width: 720px) {
  /* En tarjeta: la etiqueta a la izquierda y el contenido (equipo + insignia) agrupado a la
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
