<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { Plus, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import Pagination from "@/components/common/Pagination.vue";
import ModalCard from "@/components/common/ModalCard.vue";
import EquipoInfoCard from "@/components/equipos/EquipoInfoCard.vue";
import AdvancedFilter from "@/components/filters/AdvancedFilter.vue";
import { equipmentFilterFields } from "@/config/equipmentFilterFields";
import { equipoService } from "@/services/equipoService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { ubicacionesParaFiltro, useFiltroAvanzado } from "@/composables/useFiltroAvanzado";
import { dondeEstaEquipo } from "@/utils/dondeEstaEquipo";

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

const columns = [
  { key: "type", label: "Equipo" },
  { key: "brandModel", label: "Marca / Modelo" },
  { key: "serial", label: "Serial" },
  { key: "asset", label: "Código activo" },
  { key: "location", label: "Dónde está" },
];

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

const rows = computed(() =>
  equipment.value.map((x) => ({
    ...x,
    id: x.equipoId,
    type:
      types.value.find((t) => t.tipoEquipoId === x.tipoEquipoId)?.nombre ||
      `Tipo #${x.tipoEquipoId}`,
    brandModel: `${x.marca} ${x.modelo}`,
    serial: x.numeroSerie || "—",
    asset: x.codigoActivo || "—",
    location: dondeEsta(x),
  })),
);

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
        ...parametroFiltro(),
      }),
      catalogoService.allLocations(),
      catalogoService.allTypes(),
    ]);
    equipment.value = filas(equipos);
    totalItems.value = aPagina(equipos).totalItems;
    locations.value = ubicaciones;
    types.value = tipos;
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
      <RouterLink v-if="!auth.esFilial" class="btn btn-primary" to="/equipos/nuevo"
        ><Plus :size="16" /> Nuevo equipo</RouterLink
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
    <BaseCard :padded="false">
      <div v-if="loading" class="page-loading">Cargando equipos…</div>
      <BaseTable v-else :columns="columns" :rows="rows" @view="(row) => (selectedId = row.id)" />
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
  </div>
</template>
