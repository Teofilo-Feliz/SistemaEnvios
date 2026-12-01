<script setup>
import { onMounted, ref } from "vue";
import FilaTiempo from "./FilaTiempo.vue";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";

/**
 * Los tiempos con los que el sistema vigila la custodia. El rango lo fija la base; aquí solo se
 * elige dentro de él.
 */
const emit = defineEmits(["cambio"]);

// Nombre corto para cada tiempo; la descripción larga viene de la base.
const NOMBRES = {
  MIN_ALERTA_ESCANEO: "QR escaneado sin confirmar",
  HORAS_ALERTA_RECEPCION_FILIAL: "Recepción pendiente en la filial",
  MIN_INTERVALO_REVISION_ALERTAS: "Frecuencia de revisión",
  HORAS_ALERTA_RECOGIDA_TRAMITE: "Horas para alertar envío sin recoger por Trámite",
  HORAS_ALERTA_TRASLADO_TRAMITE: "Horas para alertar traslado de Trámite demorado",
  MIN_ALERTA_CONFIRMACION_SEDE: "Minutos para alertar entrega en la sede sin confirmar",
  MIN_ALERTA_CONFIRMACION_TECNOLOGIA:
    "Minutos para alertar entrega de Trámite en Tecnología sin confirmar",
  HORAS_AVISO_PROBLEMA_TECNOLOGIA:
    "Horas que dura el aviso a Trámite de equipos con problema en Tecnología",
};

// Cuándo aplica cada tiempo, si no es en la próxima revisión de alertas.
const APLICA = {
  HORAS_AVISO_PROBLEMA_TECNOLOGIA:
    "Aplica de inmediato: la campana de Trámite muestra los avisos de las últimas horas indicadas, también los ya creados.",
};

const ui = useUiStore();
const loading = ref(true);
const parametros = ref([]);

async function load() {
  try {
    parametros.value = (await parametroService.listar()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los tiempos.", "error");
  } finally {
    loading.value = false;
  }
}

async function alGuardar() {
  emit("cambio");
  await load();
}

onMounted(load);
</script>

<template>
  <div class="cfg-block">
    <div v-if="loading" class="cfg-empty">Cargando…</div>
    <div v-else-if="!parametros.length" class="cfg-empty">
      <strong>No hay tiempos configurados</strong>
      Falta ejecutar el script de custodia en la base de datos.
    </div>
    <FilaTiempo
      v-for="p in parametros"
      v-else
      :key="p.codigo"
      :parametro="p"
      :titulo="NOMBRES[p.codigo] || p.codigo"
      :aplica="APLICA[p.codigo] || 'Aplica desde la próxima revisión de alertas.'"
      @guardado="alGuardar"
    />
  </div>
</template>
