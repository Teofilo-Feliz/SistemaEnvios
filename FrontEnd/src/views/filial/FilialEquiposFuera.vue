<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import Pagination from "@/components/common/Pagination.vue";
import AdvancedFilter from "@/components/filters/AdvancedFilter.vue";
import { equiposFueraFilterFields } from "@/config/equiposFueraFilterFields";
import { casoService } from "@/services/casoService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { estadosParaFiltro, useFiltroAvanzado } from "@/composables/useFiltroAvanzado";

// Los equipos de la filial que salieron y no han vuelto: lo que el tablero cuenta como "fuera,
// con caso abierto", con el estado en que va cada uno.
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const loading = ref(true);
const equipos = ref([]);
const states = ref([]);
const types = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);
const { buscar, limpiar, parametroFiltro } = useFiltroAvanzado({ page, cargar: () => load() });

const HACIA_TECNOLOGIA = 1;

const columns = [
  { key: "tipo", label: "Equipo" },
  { key: "marcaModelo", label: "Marca / Modelo" },
  { key: "serial", label: "Serial" },
  { key: "activo", label: "Código activo" },
  { key: "numeroTicket", label: "Ticket" },
  { key: "status", label: "Estado" },
  { key: "rumbo", label: "Va hacia" },
  { key: "numeroEnvio", label: "Envío" },
  { key: "diasFuera", label: "Días fuera" },
];

const sources = computed(() => ({
  states: estadosParaFiltro(states.value),
  types: types.value.map((x) => ({ value: String(x.tipoEquipoId), label: x.nombre })),
}));

// El estado es el del envío de su movimiento más reciente; "Va hacia" dice si es la ida o ya la
// vuelta, que con el mismo "En tránsito" no se distingue.
const rows = computed(() =>
  equipos.value.map((x) => ({
    id: x.equipoId,
    envioId: x.envioId,
    tipo: x.tipoEquipo,
    marcaModelo: [x.marca, x.modelo].filter(Boolean).join(" / ") || "—",
    serial: x.numeroSerie || "—",
    activo: x.codigoActivo || "—",
    numeroTicket: x.numeroTicket,
    status: x.estadoCodigo,
    rumbo: x.direccion === HACIA_TECNOLOGIA ? "Tecnología" : "La filial (de vuelta)",
    numeroEnvio: x.numeroEnvio,
    diasFuera: x.diasFuera === 1 ? "1 día" : `${x.diasFuera} días`,
  })),
);

const subtitulo = computed(() =>
  auth.filialNombre
    ? `Equipos de ${auth.filialNombre} que salieron y todavía no han vuelto`
    : "Equipos que salieron y todavía no han vuelto",
);

async function load() {
  loading.value = true;
  try {
    const [pagina, estados, tipos] = await Promise.all([
      casoService.fueraDeMiFilial({ page: page.value, pageSize, ...parametroFiltro() }),
      catalogoService.allStates(),
      catalogoService.allTypes(),
    ]);
    equipos.value = filas(pagina);
    totalItems.value = aPagina(pagina).totalItems;
    states.value = estados;
    types.value = tipos;
  } catch (error) {
    ui.notify(
      error.userMessage || "No fue posible cargar los equipos fuera de la filial.",
      "error",
    );
  } finally {
    loading.value = false;
  }
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
</script>

<template>
  <div>
    <PageHeader title="Equipos fuera de la filial" :subtitle="subtitulo">
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>
    <AdvancedFilter
      :fields="equiposFueraFilterFields"
      :sources="sources"
      :loading="loading"
      @search="buscar"
      @clear="limpiar"
    />
    <BaseCard :padded="false">
      <BaseTable
        :columns="columns"
        :rows="rows"
        :loading="loading"
        @view="(row) => router.push(`/envios/${row.envioId}`)"
      />
      <Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </BaseCard>
  </div>
</template>
