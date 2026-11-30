<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { CheckCircle2, Clock3, RefreshCw, Truck, UserRoundSearch } from "lucide-vue-next";
import { useRouter, useRoute } from "vue-router";
import PageHeader from "@/components/common/PageHeader.vue";
import { aPagina, filas } from "@/services/paginacion";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import AdvancedFilter from "@/components/filters/AdvancedFilter.vue";
import DashboardKpiCard from "@/components/dashboard/DashboardKpiCard.vue";
import Pagination from "@/components/common/Pagination.vue";
import { filterFields } from "@/config/filterFields";
import { envioService } from "@/services/envioService";
import { catalogoService } from "@/services/catalogoService";
import { dashboardService } from "@/services/dashboardService";
import { useUiStore } from "@/stores/uiStore";
import { isInternalTransport, ESTRATEGIA_PRIVADA } from "@/utils/transport";
import { confirmAction, notifyNotificationsChanged } from "@/utils/confirm";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { estadosParaFiltro, useFiltroAvanzado } from "@/composables/useFiltroAvanzado";
const router = useRouter(),
  route = useRoute(),
  ui = useUiStore(),
  loading = ref(true),
  rows = ref([]),
  locations = ref([]),
  states = ref([]);
const page = ref(1),
  pageSize = 10;
const { buscar, limpiar, parametroFiltro } = useFiltroAvanzado({
  page,
  cargar: () => load(),
  // Acceso directo desde el tablero (?estado=EN_TRANSITO): se filtra por código de etapa.
  inicial: route.query.estado
    ? {
        logic: "AND",
        rules: [
          {
            type: "rule",
            field: "estadoCodigo",
            operator: "equals",
            value: String(route.query.estado),
          },
        ],
      }
    : null,
});
const totalItems = ref(0);
// Totales por etapa de TODOS los envíos de Transportación, contados en el servidor. Antes las
// tarjetas contaban solo la página visible (10 filas), así que nunca pasaban de 10.
const porEtapa = ref([]);
const contar = (codigos) =>
  porEtapa.value.filter((x) => codigos.includes(x.codigo)).reduce((suma, x) => suma + x.total, 0);
const esHaciaTecnologia = (x) =>
  x.direccion === 1 || String(x.direccion).toLowerCase() === "haciatecnologia";
const columns = [
  { key: "number", label: "Envío" },
  { key: "origin", label: "Origen" },
  { key: "destination", label: "Destino" },
  { key: "status", label: "Estado" },
];
const sources = computed(() => ({
  // Solo sus etapas: la lista ya está acotada a ellas, cualquier otro estado daría vacío.
  states: estadosParaFiltro(states.value, { soloCodigos: ETAPAS_TRANSPORTACION }),
  locations: locations.value.map((x) => ({
    value: String(x.ubicacionId),
    label: x.nombre,
  })),
  directions: [
    { value: "1", label: "Filial → Tecnología" },
    { value: "2", label: "Tecnología → Filial" },
  ],
}));
const stats = computed(() => [
  {
    title: "Pendientes de confirmación",
    value: contar(["ENTREGADO_CHOFER"]),
    icon: Clock3,
    tone: "amber",
  },
  {
    // Antes "Confirmados", que contaba lo mismo que "En tránsito": al confirmar, el chofer pasa
    // el envío directo a tránsito. Lo que sí espera algo de Transportación es asignarle chofer.
    title: "Esperando chofer",
    value: contar(["EN_TRANSPORTACION"]),
    icon: UserRoundSearch,
    tone: "blue",
  },
  {
    title: "En tránsito",
    value: contar(["EN_TRANSITO"]),
    icon: Truck,
    tone: "indigo",
  },
  {
    title: "Recibidos",
    value: contar(["RECIBIDO_TRANSPORTACION", "RECIBIDO_FILIAL"]),
    icon: CheckCircle2,
    tone: "green",
  },
]);
// El filtro lo resuelve el servidor sobre todas las páginas. Antes se aplicaba en el navegador
// solo a la página visible, así que un envío que coincidía en la página 2 no aparecía.
const filtered = computed(() => rows.value);
// La página ya viene cortada del servidor. Asignar el chofer manda el envío a ruta, así que
// ya no hay una bandeja de "chofer asignado" esperando un despacho aparte.
const otherRows = computed(() => filtered.value);
const ETAPAS_TRANSPORTACION = [
  "ENTREGADO_CHOFER",
  "EN_TRANSITO",
  // El chofer lo dejó en la sede y falta que Transportación lo confirme.
  "PENDIENTE_RECEPCION_TRANSPORTACION",
  "RECIBIDO_TRANSPORTACION",
  "INCIDENCIA_TRANSPORTACION",
  "DESPACHADO_TECNOLOGIA",
  "EN_TRANSPORTACION",
];
async function load() {
  loading.value = true;
  try {
    // Solo las etapas que custodia Transportación, paginadas en el servidor.
    const [e, l, s, resumen] = await Promise.all([
      envioService.paged({
        page: page.value,
        pageSize,
        estadoCodigos: ETAPAS_TRANSPORTACION,
        // El privado no pasa por Transportación. La regla estaba solo en el alcance del backend,
        // que no se aplica a Global ni a Tecnología: abrían este módulo y veían envíos privados.
        // Se excluye por estrategia, no se exige la institucional: un envío recién despachado por
        // Tecnología todavía no tiene transporte y es de los que sí hay que atender aquí.
        excluirEstrategiaTransporte: ESTRATEGIA_PRIVADA,
        ...parametroFiltro(),
      }),
      catalogoService.allLocations(),
      catalogoService.allStates(),
      // Si los totales fallan, la lista igual se muestra: las tarjetas conservan lo último.
      dashboardService.transportacion().catch(() => null),
    ]);
    if (resumen?.data) porEtapa.value = resumen.data.porEtapa || [];
    locations.value = l;
    states.value = s;
    totalItems.value = aPagina(e).totalItems;
    rows.value = filas(e).map((x) => ({
      id: x.envioId,
      number: x.numeroEnvio,
      origin:
        locations.value.find((y) => y.ubicacionId === x.ubicacionOrigenId)?.nombre ||
        `Ubicación #${x.ubicacionOrigenId}`,
      destination:
        locations.value.find((y) => y.ubicacionId === x.ubicacionDestinoId)?.nombre ||
        `Ubicación #${x.ubicacionDestinoId}`,
      status: states.value.find((y) => y.estadoEnvioId === x.estadoEnvioId)?.codigo || "",
      estadoEnvioId: x.estadoEnvioId,
      ubicacionOrigenId: x.ubicacionOrigenId,
      ubicacionDestinoId: x.ubicacionDestinoId,
      numeroEnvio: x.numeroEnvio,
      direccion: String(x.direccion),
      // Solo el transporte institucional. El privado va directo de la filial a Tecnología y es
      // Tecnología quien confirma su llegada —así lo exige el endpoint, con recepciones.gestionar,
      // y así lo resuelve EstadoEnvioService, que manda el privado a ESPERA_TECNOLOGIA.
      //
      // Aquí decía `Boolean(x.estrategiaTransporte)`, y la estrategia vale 1 o 2: Boolean(2) es
      // true, así que la acción se ofrecía también sobre los privados. El helper ya estaba
      // importado en este archivo, sin usar.
      //
      // Y solo hacia Tecnología: un envío hacia la filial también pasa por EN_TRANSITO, pero
      // quien lo recibe es la filial, y el endpoint lo rechaza con "no está en tránsito hacia
      // Tecnología".
      canConfirm:
        states.value.find((y) => y.estadoEnvioId === x.estadoEnvioId)?.codigo === "EN_TRANSITO" &&
        isInternalTransport(x.estrategiaTransporte) &&
        esHaciaTecnologia(x) &&
        // Si un chofer lo tiene, la llegada la marca él ("Entregué en la sede"), no Transportación.
        !x.choferACargo,
      confirmTitle: "Confirmar llegada a Tecnología",
    }));
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar transportación.", "error");
  } finally {
    loading.value = false;
  }
}
async function confirmArrival(row) {
  const accepted = await confirmAction({
    title: "Confirmar llegada a Transportación",
    text: `¿Confirmas que el envío ${row.number} llegó a Transportación? Pasará a espera de Tecnología.`,
    confirmText: "Confirmar llegada",
  });
  if (!accepted) return;
  try {
    await envioService.confirmTransportArrival(row.id);
    notifyNotificationsChanged();
    ui.notify("Llegada confirmada. Tecnología recibió el aviso.");
    await load();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible confirmar la llegada.", "error");
  }
}
onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
// Cambiar de página vuelve a consultar: el corte lo hace el servidor, no el navegador.
watch(page, load);
</script>
<template>
  <div>
    <PageHeader title="Transportación" subtitle="Control de confirmaciones, tránsito y recepciones"
      ><button class="btn btn-ghost" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button></PageHeader
    >
    <div class="module-stats">
      <DashboardKpiCard v-for="stat in stats" :key="stat.title" v-bind="stat" />
    </div>
    <AdvancedFilter
      :fields="filterFields"
      :sources="sources"
      :loading="loading"
      @search="buscar"
      @clear="limpiar"
    />
    <BaseCard title="Seguimiento y confirmaciones" :padded="false"
      ><BaseTable
        :columns="columns"
        :rows="otherRows"
        :loading="loading"
        @confirm="confirmArrival"
        @view="(row) => router.push(`/envios/${row.id}`)" /><Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
    /></BaseCard>
  </div>
</template>
