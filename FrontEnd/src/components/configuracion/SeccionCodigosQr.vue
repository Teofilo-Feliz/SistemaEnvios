<script setup>
import { onMounted, ref } from "vue";
import FilaDuracion from "./FilaDuracion.vue";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";

/**
 * Cuánto dura cada código QR antes de vencer, uno por cada paso del recorrido. Cada código guarda
 * su vencimiento al generarse: un cambio aquí vale para los que se generen desde ese momento, no
 * acorta ni alarga los que ya se mostraron.
 */
const emit = defineEmits(["cambio"]);

// Nombre y explicación de cada código, en el orden del recorrido (el servidor ya los da así).
const CODIGOS = {
  MIN_VENCIMIENTO_QR_CHOFER: {
    titulo: "QR de entrega al chofer",
    ayuda:
      "El QR que el chofer escanea al recibir un envío. Si no lo escanea a tiempo, vence y el envío vuelve a quien lo entregó.",
  },
  MIN_VENCIMIENTO_CODIGO_SEDE: {
    titulo: "Código del chofer en la sede",
    ayuda:
      "El QR o código que el chofer muestra en la sede para que Transportación confirme la entrega. Si vence, el chofer genera uno nuevo.",
  },
  MIN_VENCIMIENTO_CODIGO_FILIAL: {
    titulo: "Código del chofer en la filial",
    ayuda:
      "El QR o código que el chofer muestra en la filial para que la filial confirme la entrega. Si vence, el chofer genera uno nuevo.",
  },
  MIN_VENCIMIENTO_CODIGO_TECNOLOGIA: {
    titulo: "Código de Trámite en Tecnología",
    ayuda:
      "El QR o código que Trámite y Archivo muestra en Tecnología para que soporte técnico confirme la entrega. Si vence, Trámite genera uno nuevo.",
  },
};
const APLICA =
  "Vale para los códigos que se generen desde ahora; los que ya se mostraron vencen a la hora que tenían.";

const ui = useUiStore();
const loading = ref(true);
const parametros = ref([]);

async function load() {
  try {
    parametros.value = (await parametroService.listarCodigosQr()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los tiempos de los códigos.", "error");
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
      <strong>No hay tiempos de códigos configurados</strong>
      Falta ejecutar el script de códigos QR en la base de datos.
    </div>
    <FilaDuracion
      v-for="p in parametros"
      v-else
      :key="p.codigo"
      :parametro="p"
      :titulo="CODIGOS[p.codigo]?.titulo || p.codigo"
      :ayuda="CODIGOS[p.codigo]?.ayuda"
      :aplica="APLICA"
      @guardado="alGuardar"
    />
  </div>
</template>
