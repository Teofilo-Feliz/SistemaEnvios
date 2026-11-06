<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";

defineProps({ items: { type: Array, default: () => [] } });
// Las alertas de custodia y las de GLPI piden actuar: van con su mensaje completo y en otro color.
const esCustodia = (item) => /^(CUSTODIA_|GLPI_)/.test(String(item.tipo));
// Un aviso sin envío ("GLPI responde de nuevo") lleva a donde se actúa: Configuración.
const destino = (item) =>
  item.envioId ? `/envios/${item.envioId}` : "/administracion/configuracion?seccion=glpi";
const titulo = (item) => (item.numeroEnvio ? `${item.titulo} · ${item.numeroEnvio}` : item.titulo);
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
