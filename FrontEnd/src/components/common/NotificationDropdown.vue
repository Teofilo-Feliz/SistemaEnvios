<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import { TIPO_TECNOLOGIA_SIN_CONFIRMAR } from "@/config/vistasTecnologia";
import { destinoNotificacion, tituloNotificacion } from "@/utils/destinoNotificacion";

defineProps({
  items: { type: Array, default: () => [] },
  // Ids recién llegados (useAvisoDeNuevas): entran deslizándose y quedan resaltados unos segundos.
  nuevas: { type: Set, default: () => new Set() },
  // Ids que dejaron de ser nuevos hace un instante: su resaltado se desvanece.
  apagando: { type: Set, default: () => new Set() },
});
const auth = useAuthStore();
// Las alertas de custodia, de Trámite y Archivo y las de GLPI piden actuar: van con su mensaje
// completo y en otro color.
const esCustodia = (item) =>
  /^(CUSTODIA_|TRAMITE_|SEDE_|GLPI_)/.test(String(item.tipo)) ||
  item.tipo === TIPO_TECNOLOGIA_SIN_CONFIRMAR;
// A dónde lleva cada aviso: la misma regla que el toast de llegada (utils/destinoNotificacion).
const destino = (item) => destinoNotificacion(item, auth.perfilNombre);
const titulo = tituloNotificacion;
</script>

<template>
  <div class="dropdown-panel notifications">
    <div class="dropdown-heading"><strong>Notificaciones</strong></div>
    <div v-if="!items.length" class="notification-item">
      <Bell class="info" :size="18" />
      <div><p>No tienes notificaciones pendientes.</p></div>
    </div>
    <RouterLink
      v-for="item in items"
      :key="item.notificacionId"
      class="notification-item"
      :class="{
        'es-nueva': nuevas.has(item.notificacionId),
        'se-apaga': apagando.has(item.notificacionId),
      }"
      :to="destino(item)"
    >
      <AlertTriangle v-if="esCustodia(item)" class="warning" :size="18" />
      <Bell v-else class="info" :size="18" />
      <div>
        <p>{{ titulo(item) }}</p>
        <p v-if="esCustodia(item)" class="notification-detalle">{{ item.mensaje }}</p>
        <small>{{ new Date(item.fechaCreacion).toLocaleString("es-DO") }}</small>
      </div>
    </RouterLink>
    <RouterLink class="dropdown-footer" to="/notificaciones">Ver todas</RouterLink>
  </div>
</template>

<style scoped>
.notification-detalle {
  color: #5b6779;
  white-space: normal;
  margin-top: 2px !important;
}
</style>
