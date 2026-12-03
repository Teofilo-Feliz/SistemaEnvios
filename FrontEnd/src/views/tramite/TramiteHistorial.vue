<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { ArrowLeft } from "lucide-vue-next";
import FiltrosHistorial from "@/components/historial/FiltrosHistorial.vue";
import BitacoraHistorial from "@/components/historial/BitacoraHistorial.vue";
import { tramiteService } from "@/services/tramiteService";
import { useAuthStore } from "@/stores/authStore";
import { useReglasStore } from "@/stores/reglasStore";
import { hoyRD } from "@/utils/fechas";

// Lo que el usuario recogió y entregó, por día en hora de República Dominicana. El servidor
// agrupa los días; aquí se elige el rango (por defecto, los últimos días que fija el
// superadministrador en Configuración › Límites de operación, contando hoy).
// El superadministrador ve el de todos en Trámite y Archivo › Historial,
// dentro del sistema.
const router = useRouter();
const esGlobal = useAuthStore().esGlobal;
if (esGlobal) router.replace("/tramite-archivo/historial");

const desde = ref(hoyRD(useReglasStore().reglas.diasHistorialPorDefecto - 1));
const hasta = ref(hoyRD());
const cargando = ref(true);
const error = ref("");
const diasServidor = ref([]);

const ESTADOS = {
  RECOGIDO: { texto: "Recogido", tono: "info", uno: "recogido", varios: "recogidos" },
  ENTREGADO: { texto: "Entregado", tono: "ok", uno: "entregado", varios: "entregados" },
  ENTREGADO_EN_NOMBRE: {
    texto: "Entregado en nombre de otro",
    tono: "ok",
    uno: "entregado en nombre de otro",
    varios: "entregados en nombre de otro",
  },
};

const equipos = (n) => (n === 1 ? "1 equipo" : `${n} equipos`);

const dias = computed(() =>
  diasServidor.value.map((dia) => ({
    fecha: dia.fecha,
    movimientos: dia.movimientos.map((mov, i) => ({
      clave: `${mov.numeroEnvio}-${mov.accion}-${mov.fecha}-${i}`,
      fecha: mov.fecha,
      titulo: mov.numeroEnvio,
      estado: ESTADOS[mov.accion] || { texto: mov.accion, tono: "neutro" },
      lineas: [`${mov.filial}, ${equipos(mov.equipos)}`],
    })),
  })),
);

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  error.value = "";
  if (desde.value && hasta.value && desde.value > hasta.value) {
    error.value = "La fecha «Desde» no puede ser posterior a «Hasta».";
    diasServidor.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = true;
  try {
    const { data } = await tramiteService.obtenerHistorial(desde.value, hasta.value);
    if (esta === consulta) diasServidor.value = data.dias ?? [];
  } catch (e) {
    // El mensaje del servidor tal cual (p. ej. el límite de días del rango).
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar tu historial.";
      diasServidor.value = [];
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

watch([desde, hasta], cargar);
onMounted(() => {
  if (!esGlobal) cargar();
});
</script>

<template>
  <section class="historial">
    <router-link to="/tramite" class="chofer-boton secundario volver">
      <ArrowLeft :size="18" /> Volver al inicio
    </router-link>

    <FiltrosHistorial v-model:desde="desde" v-model:hasta="hasta" titulo="Mi historial" />

    <BitacoraHistorial
      :dias="dias"
      :cargando="cargando"
      :error="error"
      vacio="No recogiste ni entregaste nada en esas fechas."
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
/* En la PC el regreso va a su ancho, no a lo ancho de la pantalla. */
@media (min-width: 900px) {
  .volver {
    justify-self: start;
    width: auto;
    min-height: 44px;
    padding: 0 18px;
    font-size: 15px;
  }
}
</style>
