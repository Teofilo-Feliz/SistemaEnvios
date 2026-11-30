<script setup>
import { onMounted, ref } from "vue";
import { AlertTriangle } from "lucide-vue-next";
import { custodiaService } from "@/services/custodiaService";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";

/**
 * Franja con las alertas de custodia que siguen abiertas: el chofer escaneó y no confirma, o la
 * filial no verifica lo que el chofer le dejó, o Transportación no confirma lo que el chofer dejó
 * en la sede (SEDE_SIN_CONFIRMAR). El backend las filtra por el alcance del usuario,
 * así que la filial ve las suyas y Transportación todas las del transporte institucional.
 * Desaparecen solas cuando alguien resuelve la entrega.
 */
const alertas = ref([]);

async function consultar() {
  try {
    const { data } = await custodiaService.alertas();
    alertas.value = data;
  } catch {
    // Una alerta que no se pudo consultar no debe tapar la pantalla: la próxima consulta lo corrige.
  }
}

const desde = (fecha) => {
  const minutos = Math.max(0, Math.round((Date.now() - new Date(fecha).getTime()) / 60000));
  if (minutos < 60) return `hace ${minutos} min`;
  const horas = Math.floor(minutos / 60);
  return horas < 48 ? `hace ${horas} h` : `hace ${Math.floor(horas / 24)} días`;
};

useConsultaPeriodica(consultar, 60000);
onMounted(consultar);
</script>

<template>
  <div v-if="alertas.length" class="alertas-custodia" role="alert">
    <strong><AlertTriangle :size="16" /> Alertas de custodia ({{ alertas.length }})</strong>
    <ul>
      <li v-for="a in alertas" :key="`${a.tipo}-${a.envioId}`">
        <RouterLink :to="`/envios/${a.envioId}`">{{ a.numeroEnvio }}</RouterLink>
        — {{ a.mensaje }} <small>({{ desde(a.desde) }})</small>
      </li>
    </ul>
  </div>
</template>

<style scoped>
.alertas-custodia {
  border-left: 4px solid #b42318;
  background: #fdecea;
  color: #7a1b13;
  border-radius: 6px;
  padding: 10px 14px;
  margin-bottom: 16px;
}
.alertas-custodia strong {
  display: flex;
  align-items: center;
  gap: 6px;
}
.alertas-custodia ul {
  margin: 6px 0 0;
  padding-left: 20px;
}
.alertas-custodia a {
  font-weight: 600;
  color: inherit;
}
</style>
