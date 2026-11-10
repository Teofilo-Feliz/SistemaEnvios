<script setup>
import { computed } from "vue";
import VueApexCharts from "vue3-apexcharts";

const props = defineProps({
  type: { type: String, default: "line" },
  data: { type: Object, default: () => ({ labels: [], datasets: [] }) },
  // Columnas con nombres largos (filiales). Por defecto el eje los inclinaba a 45° y se
  // cortaban; aquí van rectos, partidos en renglones, con la cantidad encima de cada columna.
  etiquetasLargas: { type: Boolean, default: false },
});
const columnas = computed(() => props.etiquetasLargas && props.type === "bar");
const TINTA = "#4c5970";
const TINTA_SUAVE = "#718096";

/** "San Francisco de Macorís" -> ["San Francisco", "de Macorís"]; ApexCharts dibuja un renglón por elemento. */
function enRenglones(texto, ancho = 14) {
  const renglones = [];
  for (const palabra of String(texto ?? "")
    .split(/\s+/)
    .filter(Boolean)) {
    const ultimo = renglones[renglones.length - 1];
    if (ultimo && (ultimo + " " + palabra).length <= ancho)
      renglones[renglones.length - 1] = ultimo + " " + palabra;
    else renglones.push(palabra);
  }
  return renglones.length > 1 ? renglones : renglones[0] || "";
}

const chartType = computed(() =>
  props.type === "doughnut" ? "donut" : props.type === "bar" ? "bar" : "line",
);
const series = computed(() => {
  const datasets = props.data?.datasets || [];
  if (chartType.value === "donut") return datasets[0]?.data || [];
  return datasets.map((dataset) => ({ name: dataset.label, data: dataset.data || [] }));
});

const options = computed(() => (columnas.value ? opcionesColumnas() : opcionesBase()));

function opcionesColumnas() {
  const etiquetas = props.data?.labels || [];
  return {
    chart: {
      type: "bar",
      toolbar: { show: false },
      fontFamily: "Inter, system-ui, sans-serif",
      animations: { enabled: true, speed: 350 },
    },
    colors: (props.data?.datasets || [])
      .map((dataset) => dataset.borderColor || dataset.backgroundColor)
      .flat()
      .filter(Boolean),
    plotOptions: {
      bar: {
        columnWidth: "46%",
        borderRadius: 5,
        borderRadiusApplication: "end",
        dataLabels: { position: "top" },
      },
    },
    // La cantidad va encima de cada columna, en color de texto: no hace falta leer el eje.
    dataLabels: {
      enabled: true,
      offsetY: -20,
      style: { fontSize: "12px", fontWeight: 600, colors: [TINTA] },
    },
    legend: { show: false },
    grid: {
      borderColor: "#eef1f5",
      strokeDashArray: 3,
      padding: { top: 6, left: 6, right: 6 },
    },
    xaxis: {
      categories: etiquetas.map((x) => enRenglones(x)),
      labels: {
        rotate: 0,
        rotateAlways: false,
        hideOverlappingLabels: false,
        trim: false,
        style: { colors: TINTA, fontSize: "11px" },
      },
      axisBorder: { show: true, color: "#e3e8eb" },
      axisTicks: { show: false },
    },
    // Las cantidades ya están sobre las columnas; el eje solo da la escala, discreto.
    yaxis: {
      min: 0,
      forceNiceScale: true,
      labels: { style: { colors: TINTA_SUAVE, fontSize: "11px" } },
    },
    states: { hover: { filter: { type: "darken", value: 0.88 } } },
    tooltip: {
      theme: "light",
      x: { formatter: (_valor, { dataPointIndex }) => etiquetas[dataPointIndex] ?? "" },
    },
  };
}

const opcionesBase = () => ({
  chart: {
    type: chartType.value,
    toolbar: { show: false },
    fontFamily: "Inter, system-ui, sans-serif",
    animations: { enabled: true, speed: 350 },
    stacked: props.type === "bar",
  },
  colors: (props.data?.datasets || [])
    .map((dataset) => dataset.borderColor || dataset.backgroundColor)
    .flat()
    .filter(Boolean),
  labels: props.data?.labels || [],
  legend: {
    position: "bottom",
    fontSize: "11px",
    labels: { colors: "#526174" },
    itemMargin: { horizontal: 8, vertical: 2 },
  },
  stroke: {
    curve: "smooth",
    width: chartType.value === "line" ? 2 : 0,
  },
  markers: { size: chartType.value === "line" ? 3 : 0, strokeWidth: 0 },
  fill: {
    type: chartType.value === "line" ? "solid" : "solid",
    opacity: chartType.value === "line" ? 0.16 : 1,
  },
  dataLabels: { enabled: false },
  grid: { borderColor: "#e9edf3", strokeDashArray: 3 },
  xaxis: {
    categories: props.data?.labels || [],
    labels: { style: { colors: "#718096", fontSize: "11px" } },
    axisBorder: { show: false },
    axisTicks: { show: false },
  },
  yaxis: {
    min: 0,
    labels: { style: { colors: "#718096", fontSize: "11px" } },
  },
  plotOptions: {
    bar: { borderRadius: 2, columnWidth: "58%" },
    pie: { donut: { size: "64%" } },
  },
  tooltip: { theme: "light" },
  responsive: [{ breakpoint: 640, options: { legend: { fontSize: "10px" } } }],
});
</script>

<template>
  <div class="chart-wrap apex-chart-wrap">
    <VueApexCharts :type="chartType" height="100%" :options="options" :series="series" />
  </div>
</template>
