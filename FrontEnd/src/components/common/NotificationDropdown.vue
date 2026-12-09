<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import { TIPO_TECNOLOGIA_SIN_CONFIRMAR } from "@/config/vistasTecnologia";
import { destinoNotificacion, tituloNotificacion } from "@/utils/destinoNotificacion";
import { haceCuanto } from "@/utils/fechas";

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
// "abrir": el usuario tocó un aviso (AppTopbar lo marca leído y lo saca de la lista; la navegación
// la sigue haciendo el enlace, igual que antes). "marcar-todas": el botón del encabezado.
const emit = defineEmits(["mas", "abrir", "marcar-todas"]);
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
// Sin título (avisos viejos) se usa el mensaje, para que la fila nunca quede vacía.
const titulo = (item) => (item.titulo ? tituloNotificacion(item) : item.mensaje || "Notificación");
const fechaCompleta = (valor) => (valor ? new Date(valor).toLocaleString("es-DO") : "");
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
        @click="emit('abrir', item)"
      >
        <span class="notification-icono" :class="esCustodia(item) ? 'es-alerta' : 'es-info'">
          <AlertTriangle v-if="esCustodia(item)" :size="16" />
          <Bell v-else :size="16" />
        </span>
        <div class="notification-texto">
          <p class="notification-titulo">{{ titulo(item) }}</p>
          <p v-if="item.titulo && item.mensaje" class="notification-detalle">{{ item.mensaje }}</p>
          <small :title="fechaCompleta(item.fechaCreacion)">{{
            haceCuanto(item.fechaCreacion)
          }}</small>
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
    <div class="notification-pie">
      <button
        v-if="items.length"
        type="button"
        class="notification-marcar-todas"
        @click="emit('marcar-todas')"
      >
        Marcar todas como leídas
      </button>
      <RouterLink class="dropdown-footer" to="/notificaciones">Ver todas</RouterLink>
    </div>
  </div>
</template>

<style scoped>
/* El panel cuelga de la barra superior, que tiene la letra blanca: sin un color propio el título
   de cada notificación heredaba ese blanco y la fila se veía vacía. */
.notifications {
  color: var(--ink);
}
.notification-icono {
  flex: none;
  display: grid;
  place-items: center;
  width: 30px;
  height: 30px;
  border-radius: 50%;
}
.notification-icono.es-info {
  background: #e6eef2;
  color: var(--primary);
}
.notification-icono.es-alerta {
  background: #fff3dc;
  color: #956511;
}
.notification-texto {
  display: grid;
  gap: 2px;
  min-width: 0;
}
.notification-titulo {
  color: var(--ink);
  font-size: 13px !important;
  font-weight: 600;
  overflow-wrap: anywhere;
}
.notification-item:hover {
  background: #f5f8fa;
}
/* La lista se desplaza dentro del panel: el encabezado y "Ver todas" quedan siempre a la vista. */
.notification-list {
  max-height: min(60vh, 440px);
  overflow-y: auto;
  overscroll-behavior: contain;
  scrollbar-width: thin;
}
.notification-total {
  color: #6d7582;
  font-size: 12px;
}
/* Arriba solo el título y el total, en una línea. "Marcar todas como leídas" va al pie, junto a
   "Ver todas": en los 330 px del panel no caben los tres arriba y el botón se montaba encima. */
.dropdown-heading {
  align-items: center;
  gap: 10px;
}
.dropdown-heading .notification-total {
  margin-left: auto;
  white-space: nowrap;
}
.notification-pie {
  display: flex;
  align-items: center;
  border-top: 1px solid #edf0f4;
}
.notification-pie .dropdown-footer {
  margin-left: auto;
  padding: 11px 15px;
}
.notification-marcar-todas {
  border: 0;
  background: none;
  padding: 11px 15px;
  color: var(--primary);
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}
.notification-marcar-todas:hover {
  text-decoration: underline;
}
.notification-marcar-todas:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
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
.notification-pie .dropdown-footer:hover {
  text-decoration: underline;
}
.notification-pie .dropdown-footer:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: -2px;
}
@media (max-width: 720px) {
  .notification-list {
    max-height: calc(100vh - 190px);
  }
}
.notification-detalle {
  color: var(--muted);
  white-space: normal;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}
</style>
