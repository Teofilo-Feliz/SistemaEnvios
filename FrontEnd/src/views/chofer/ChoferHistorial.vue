<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { ArrowLeft } from "lucide-vue-next";
import FiltrosHistorial from "@/components/historial/FiltrosHistorial.vue";
import BitacoraHistorial from "@/components/historial/BitacoraHistorial.vue";
import { choferService } from "@/services/choferService";
import { useReglasStore } from "@/stores/reglasStore";
import { diaDeRD, hoyRD } from "@/utils/fechas";

// Lo que ya terminó para el chofer, por día. La pantalla principal solo muestra lo vigente.
// Quien supervisa a los choferes (Transportación, el superadministrador) lo ve en
// Transportación › Historial de los choferes, dentro del sistema.

// Por defecto, los últimos días que fija el superadministrador (Configuración › Límites de
// operación), contando hoy: igual que el historial de Trámite y Archivo.
const desde = ref(hoyRD(useReglasStore().reglas.diasHistorialPorDefecto - 1));
const hasta = ref(hoyRD());
const cargando = ref(true);
const error = ref("");
const items = ref([]);

const ESTADOS = {
  Finalizada: { texto: "Entregado", tono: "ok", uno: "entregado", varios: "entregados" },
  Rechazada: { texto: "Rechazado", tono: "error", uno: "rechazado", varios: "rechazados" },
  Reemplazada: { texto: "Reasignado", tono: "neutro", uno: "reasignado", varios: "reasignados" },
  Vencida: { texto: "QR vencido", tono: "neutro", uno: "con QR vencido", varios: "con QR vencido" },
};

// El servidor da la lista ya ordenada (lo más reciente primero); aquí se agrupa por día RD.
const dias = computed(() => {
  const porDia = new Map();
  for (const item of items.value) {
    const dia = diaDeRD(item.fecha);
    if (!porDia.has(dia)) porDia.set(dia, []);
    porDia.get(dia).push({
      clave: `${item.envioId}-${item.fecha}`,
      fecha: item.fecha,
      titulo: item.numeroEnvio,
      estado: ESTADOS[item.resultado] || { texto: item.resultado, tono: "neutro" },
      lineas: [
        `${item.origen} → ${item.destino}`,
        ...(item.motivo ? [`Motivo: ${item.motivo}`] : []),
      ],
    });
  }
  return [...porDia].map(([fecha, movimientos]) => ({ fecha, movimientos }));
});

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  error.value = "";
  if (desde.value && hasta.value && desde.value > hasta.value) {
    error.value = "La fecha «Desde» no puede ser posterior a «Hasta».";
    items.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = true;
  try {
    const { data } = await choferService.historial(desde.value, hasta.value);
    if (esta === consulta) items.value = data;
  } catch (e) {
    // El mensaje del servidor tal cual (p. ej. el límite de días del rango).
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar tu historial.";
      items.value = [];
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

watch([desde, hasta], cargar);
onMounted(cargar);
</script>

<template>
  <section class="historial">
    <router-link to="/chofer" class="chofer-boton secundario">
      <ArrowLeft :size="18" /> Volver a mis envíos
    </router-link>

    <FiltrosHistorial v-model:desde="desde" v-model:hasta="hasta" titulo="Mi historial" />

    <BitacoraHistorial
      :dias="dias"
      :cargando="cargando"
      :error="error"
      vacio="No terminaste entregas en esas fechas."
    />
  </section>
</template>

<style scoped>
.historial {
  display: grid;
  gap: 12px;
}
.historial > .chofer-boton,
.historial :deep(.filtros) {
  margin: 0;
}
</style>
