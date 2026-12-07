<script setup>
import { computed, onMounted, ref, watch } from "vue";
import {
  Maximize,
  PackageOpen,
  RefreshCw,
  Truck,
  AlertTriangle,
  Clock3,
  PackageCheck,
  Search,
  CheckCircle2,
  Monitor,
  FolderOpen,
} from "lucide-vue-next";
import { useRoute, useRouter } from "vue-router";
import { useAuthStore } from "@/stores/authStore";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import DashboardChart from "@/components/dashboard/DashboardChart.vue";
import DashboardTabs from "@/components/dashboard/DashboardTabs.vue";
import DashboardSelector from "@/components/dashboard/DashboardSelector.vue";
import DashboardKpiCard from "@/components/dashboard/DashboardKpiCard.vue";
import DashboardWidget from "@/components/dashboard/DashboardWidget.vue";
import { useDashboard } from "@/composables/useDashboard";
// Fecha y hora de República Dominicana, como en el resto de las tablas.
const fechaRD = (valor) =>
  valor
    ? new Date(valor).toLocaleString("es-DO", {
        dateStyle: "short",
        timeStyle: "short",
        timeZone: "America/Santo_Domingo",
      })
    : "—";

const router = useRouter();
const route = useRoute();
const auth = useAuthStore();
const root = ref(null);
const MODULOS = ["general", "transportes", "tecnologia", "incidencias", "equipos"];
// Pestaña y módulo viven en la dirección (?vista=personal&modulo=equipos): al volver desde un
// envío, el tablero sigue como se dejó.
const tab = ref(route.query.vista === "personal" ? "personal" : "grupo");
const selected = ref(MODULOS.includes(route.query.modulo) ? route.query.modulo : "general");
// Global y Tecnología ya ven todos los envíos: para ellos la vista amplia es la global. Los demás
// ven la de su área. "Vista personal" deja solo los envíos que pidió el usuario.
const tabs = computed(() => [
  { key: "grupo", label: auth.mandaEnTodo ? "Vista global" : "Vista de grupo" },
  { key: "personal", label: "Vista personal" },
]);
const { data, loading, error, load } = useDashboard();
const colors = ["#3568c8", "#e0a12b", "#2d9971", "#c7535b", "#7b86a3", "#6b5cc5"];
// Los mosaicos los manda el servidor según el módulo (Equipos cuenta equipos). Aquí solo se les
// pone ícono y color por su clave.
const ASPECTO = {
  total: { icon: PackageOpen, tone: "blue" },
  enTransito: { icon: Truck, tone: "indigo" },
  incidencias: { icon: AlertTriangle, tone: "red" },
  pendientes: { icon: Clock3, tone: "amber" },
  recibidos: { icon: PackageCheck, tone: "green" },
  enRevision: { icon: Search, tone: "cyan" },
  cerrados: { icon: CheckCircle2, tone: "slate" },
  equipos: { icon: Monitor, tone: "blue" },
  equiposEnTransito: { icon: Truck, tone: "indigo" },
  equiposConIncidencia: { icon: AlertTriangle, tone: "red" },
  equiposPendientes: { icon: Clock3, tone: "amber" },
  equiposRecibidos: { icon: PackageCheck, tone: "green" },
  equiposEnRevision: { icon: Search, tone: "cyan" },
  equiposAbiertos: { icon: FolderOpen, tone: "slate" },
};
// Cada mosaico abre lo que cuenta: Incidencias su pantalla; los demás, Envíos filtrada por sus
// etapas. Antes "En tránsito" mandaba ?status= (Envíos no lo lee) y Pendientes, Recibidos y
// Cerrados abrían la lista entera.
function destino(indicador) {
  if (indicador.clave === "incidencias" || indicador.clave === "equiposConIncidencia")
    return "/incidencias";
  if (indicador.estados?.length) return `/envios?estado=${indicador.estados.join(",")}`;
  return "/envios";
}
const indicadores = computed(() =>
  (data.value?.indicadores || []).map((x) => ({
    title: x.titulo,
    value: x.valor,
    icon: ASPECTO[x.clave]?.icon || PackageOpen,
    tone: ASPECTO[x.clave]?.tone || "slate",
    path: destino(x),
  })),
);
const kpis = computed(() => indicadores.value.slice(0, 3));
const smallKpis = computed(() => indicadores.value.slice(3));
const subtitulo = computed(() => {
  const modulo = {
    general: "Resumen de la operación de envíos",
    transportes: "Envíos que pasan por Transportación",
    tecnologia: "Envíos hacia Tecnología",
    incidencias: "Envíos con incidencias",
    equipos: "Equipos dentro de los envíos",
  }[selected.value];
  return tab.value === "personal" ? `${modulo}: solo los que solicitaste` : modulo;
});
const evolution = computed(() => ({
  labels: (data.value?.evolution || []).map((x) => x.month),
  datasets: [
    {
      label: "Total",
      data: (data.value?.evolution || []).map((x) => x.total),
      borderColor: colors[0],
      backgroundColor: "#3568c820",
      fill: true,
      tension: 0.3,
    },
    {
      label: "En tránsito",
      data: (data.value?.evolution || []).map((x) => x.enTransito),
      borderColor: colors[5],
      tension: 0.3,
    },
    {
      label: "Recibidos",
      data: (data.value?.evolution || []).map((x) => x.recibidos),
      borderColor: colors[2],
      tension: 0.3,
    },
    {
      label: "Cerrados",
      data: (data.value?.evolution || []).map((x) => x.cerrados),
      borderColor: colors[3],
      tension: 0.3,
    },
  ],
}));
const statusChart = computed(() => {
  const source = data.value?.statusByMonth || [];
  const labels = [...new Set(source.map((x) => x.month))];
  const states = [...new Set(source.map((x) => x.estado))];
  return {
    labels,
    datasets: states.map((state, index) => ({
      label: state,
      data: labels.map(
        (month) => source.find((x) => x.month === month && x.estado === state)?.total || 0,
      ),
      backgroundColor: colors[index % colors.length],
      stack: "status",
    })),
  };
});
const originChart = computed(() => ({
  labels: (data.value?.shipmentsByOrigin || []).map((x) => x.label),
  datasets: [
    {
      label: "Envíos",
      data: (data.value?.shipmentsByOrigin || []).map((x) => x.total),
      backgroundColor: colors[0],
      borderRadius: 2,
    },
  ],
}));
const typeChart = computed(() => ({
  labels: (data.value?.equipmentByType || []).map((x) => x.label),
  datasets: [
    {
      label: "Equipos",
      data: (data.value?.equipmentByType || []).map((x) => x.total),
      backgroundColor: colors,
      borderWidth: 0,
    },
  ],
}));
const columns = [
  { key: "number", label: "Número" },
  { key: "status", label: "Estado" },
  { key: "date", label: "Fecha" },
];
function go(path) {
  router.push(path);
}
// Los últimos envíos vienen con el tablero: son del mismo conjunto que cuentan los mosaicos
// (pestaña y módulo), ya con el código de estado y la fecha.
const latest = computed(() =>
  (data.value?.ultimos || []).map((x) => ({
    id: x.envioId,
    number: x.numeroEnvio,
    status: x.estadoCodigo,
    date: fechaRD(x.fechaCreacion),
  })),
);
function loadDashboard() {
  return load({
    vista: tab.value === "personal" ? "personal" : undefined,
    modulo: selected.value === "general" ? undefined : selected.value,
  });
}
function fullscreen() {
  if (document.fullscreenElement) document.exitFullscreen();
  else root.value?.requestFullscreen?.();
}
watch([tab, selected], () => {
  router.replace({
    query: {
      ...route.query,
      vista: tab.value === "personal" ? "personal" : undefined,
      modulo: selected.value === "general" ? undefined : selected.value,
    },
  });
  loadDashboard();
});
onMounted(loadDashboard);
</script>
<template>
  <div ref="root" class="dashboard-page">
    <PageHeader title="Dashboard operativo" :subtitle="subtitulo"
      ><template #default
        ><button class="btn btn-secondary" :disabled="loading" @click="loadDashboard">
          <RefreshCw :size="15" /> Actualizar</button
        ><button class="btn btn-secondary" @click="fullscreen">
          <Maximize :size="15" /> Pantalla completa</button
        ><RouterLink class="btn btn-primary" to="/envios/nuevo">Nuevo envío</RouterLink></template
      ></PageHeader
    ><!-- Pestañas y selector comparten fila: antes el selector y su rótulo quedaban sueltos
         debajo, separados de las pestañas que controlan la misma vista. -->
    <div class="dashboard-nav">
      <DashboardTabs v-model="tab" :tabs="tabs" />
      <label class="dashboard-toolbar">
        <span class="dashboard-toolbar-label">Tablero</span>
        <DashboardSelector v-model="selected" />
      </label>
    </div>
    <div v-if="error" class="dashboard-alert">{{ error }}</div>
    <div class="dashboard-main-grid">
      <div class="dashboard-kpi-column">
        <DashboardKpiCard
          v-for="kpi in kpis"
          :key="kpi.title"
          v-bind="kpi"
          large
          @click="go(kpi.path)"
        />
      </div>
      <DashboardWidget
        class="dashboard-evolution-widget"
        title="Evolución de envíos en los últimos 12 meses"
        :loading="loading"
        :error="error"
        @retry="loadDashboard"
        ><DashboardChart :data="evolution" /></DashboardWidget
      ><DashboardWidget
        class="dashboard-status-widget"
        title="Estado de envíos por mes"
        :loading="loading"
        :error="error"
        @retry="loadDashboard"
        ><DashboardChart type="bar" :data="statusChart"
      /></DashboardWidget>
    </div>
    <div class="dashboard-secondary-grid">
      <div class="dashboard-secondary-kpis">
        <DashboardKpiCard
          v-for="kpi in smallKpis"
          :key="kpi.title"
          v-bind="kpi"
          @click="go(kpi.path)"
        />
      </div>
      <div class="dashboard-secondary-charts">
        <DashboardWidget
          title="Envíos por origen"
          :loading="loading"
          :error="error"
          @retry="loadDashboard"
          ><DashboardChart type="bar" etiquetas-largas :data="originChart" /></DashboardWidget
        ><DashboardWidget
          title="Equipos por tipo"
          :loading="loading"
          :error="error"
          @retry="loadDashboard"
          ><DashboardChart type="doughnut" :data="typeChart"
        /></DashboardWidget>
      </div>
    </div>
    <DashboardWidget
      class="dashboard-latest-widget"
      title="Últimos envíos"
      :loading="loading"
      :error="''"
      ><BaseTable
        :columns="columns"
        :rows="latest"
        @view="(row) => router.push(`/envios/${row.id}`)"
    /></DashboardWidget>
  </div>
</template>
