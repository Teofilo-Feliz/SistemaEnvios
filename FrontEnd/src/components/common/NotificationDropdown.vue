<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import { TIPO_TECNOLOGIA_SIN_CONFIRMAR } from "@/config/vistasTecnologia";
import { destinoNotificacion, tituloNotificacion } from "@/utils/destinoNotificacion";

defineProps({
  items: { type: Array, default: () => [] },
  total: { type: Number, default: 0 },
  hayMas: { type: Boolean, default: false },
  cargandoMas: { type: Boolean, default: false },
  // Ids recién llegados (useAvisoDeNuevas): entran deslizándose y quedan resaltados unos segundos.
  nuevas: { type: Set, default: () => new Set() },
  // Ids que dejaron de ser nuevos hace un instante: su resaltado se desvanece.
  apagando: { type: Set, default: () => new Set() },
});
const emit = defineEmits(["mas"]);
const auth = useAuthStore();
// Cerca del final de la lista se piden las siguientes: llegan de a poco, no todas de golpe.
function alDesplazar(event) {
  const lista = event.target;
  if (lista.scrollTop + lista.clientHeight >= lista.scrollHeight - 60) emit("mas");
}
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
    <div class="dropdown-heading">
      <strong>Notificaciones</strong>
      <small v-if="total" class="notification-total">
        {{ items.length < total ? `${items.length} de ${total}` : total }}
      </small>
    </div>
    <div v-if="!items.length" class="notification-item">
      <Bell class="info" :size="18" />
      <div><p>No tienes notificaciones pendientes.</p></div>
    </div>
    <div v-else class="notification-list" @scroll.passive="alDesplazar">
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
      <button
        v-if="hayMas"
        type="button"
        class="notification-mas"
        :disabled="cargandoMas"
        @click="emit('mas')"
      >
        {{ cargandoMas ? "Cargando…" : "Ver más" }}
      </button>
    </div>
    <RouterLink class="dropdown-footer" to="/notificaciones">Ver todas</RouterLink>
  </div>
</template>

<style scoped>
/* La lista se desplaza dentro del panel: el encabezado y "Ver todas" quedan siempre a la vista. */
.notification-list {
  max-height: min(60vh, 440px);
  overflow-y: auto;
  overscroll-behavior: contain;
  scrollbar-width: thin;
}
.notification-total {
  color: #8a94a5;
  font-size: 12px;
}
.notification-mas {
  display: block;
  width: 100%;
  padding: 9px;
  border: 0;
  background: #f8f9fb;
  color: var(--primary);
  font-size: 12px;
  font-weight: 600;
}
.notification-mas:hover:not(:disabled) {
  background: #eef2f4;
}
.notification-mas:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: -2px;
}
.dropdown-footer {
  border-top: 1px solid #edf0f4;
}
@media (max-width: 720px) {
  .notification-list {
    max-height: calc(100vh - 190px);
  }
}
.notification-detalle {
  color: #5b6779;
  white-space: normal;
  margin-top: 2px !important;
}
</style>
