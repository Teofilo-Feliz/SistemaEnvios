<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import { TriangleAlert } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import { configuracionService, EVENTO_GLPI_CAMBIADA } from "@/services/configuracionService";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { fechaHora } from "@/utils/fechas";

/**
 * Mientras la validación de tickets con GLPI está apagada, quienes crean o editan envíos lo ven
 * siempre: los equipos que agreguen quedan con el ticket "sin validar".
 */
const auth = useAuthStore();
const estado = ref(null);
const leAplica = computed(() => auth.can("envios.crear") || auth.can("envios.editar"));

async function consultar() {
  if (!leAplica.value) return;
  try {
    estado.value = (await configuracionService.glpi()).data;
  } catch {
    // El aviso es informativo: si no se pudo consultar, no se inventa nada.
  }
}

onMounted(() => {
  consultar();
  window.addEventListener(EVENTO_GLPI_CAMBIADA, consultar);
});
onBeforeUnmount(() => window.removeEventListener(EVENTO_GLPI_CAMBIADA, consultar));
// Fuera del intervalo de Configuración: un aviso de estado de GLPI que cambia poco; cada 2 min basta.
useConsultaPeriodica(consultar, 120000);
</script>

<template>
  <div v-if="leAplica && estado && !estado.activa" class="aviso-glpi" role="status">
    <TriangleAlert :size="16" />
    <span>
      <strong>Validación con GLPI apagada</strong>
      <template v-if="estado.desde"> desde {{ fechaHora(estado.desde) }}</template>
      <template v-if="estado.cambiadoPor"> por {{ estado.cambiadoPor }}</template
      >. Los tickets de los equipos que agregue quedan <em>sin validar</em> hasta que se revaliden.
    </span>
  </div>
</template>

<style scoped>
.aviso-glpi {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  margin-bottom: 14px;
  padding: 10px 14px;
  border: 1px solid #f3dcb0;
  border-radius: 8px;
  background: #fff7e6;
  color: #8a5a00;
  font-size: 13px;
}
.aviso-glpi svg {
  flex: none;
  margin-top: 1px;
}
</style>
