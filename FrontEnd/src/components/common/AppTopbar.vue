<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useRoute } from "vue-router";
import { Bell, Menu, PanelLeftClose, Search } from "lucide-vue-next";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { notificacionService } from "@/services/notificacionService";
import { filas } from "@/services/paginacion";
import { useAvisoDeNuevas } from "@/composables/useAvisoDeNuevas";
import AppBreadcrumb from "./AppBreadcrumb.vue";
import NotificationDropdown from "./NotificationDropdown.vue";
import UserMenu from "./UserMenu.vue";

const ui = useUiStore();
const auth = useAuthStore();
const query = ref("");
const showNotifications = ref(false);
const showUser = ref(false);
const notifications = ref([]);
const notificationsWrap = ref(null);
const userWrap = ref(null);
const route = useRoute();
const desktopIcon = computed(() => (ui.collapsed ? Menu : PanelLeftClose));
const notificationCount = computed(() => notifications.value.length);
// Lo nuevo entre una consulta y otra: suena (si está permitido), mueve la campana y se resalta.
const { registrar, nuevas, apagando, campanaAnimada, marcarVistas } = useAvisoDeNuevas({
  visible: () => showNotifications.value,
});

function toggleMenu() {
  if (window.innerWidth < 1024) ui.mobileOpen = !ui.mobileOpen;
  else ui.toggleSidebar();
}
function search() {
  if (query.value.trim()) ui.notify(`Búsqueda global: ${query.value}`, "info");
}
async function loadNotifications() {
  try {
    // La campana muestra un puñado: se pide una página, no el historial completo.
    // Cada perfil ve lo suyo: el Global, todo; Tecnología, los envíos por retirar; la filial y
    // Transportación, las alertas de custodia (chofer sin confirmar, QR vencido, recepción pendiente).
    notifications.value = filas(await notificacionService.mias({ pageSize: 10 }));
    registrar(notifications.value);
  } catch {
    notifications.value = [];
  }
}
async function toggleNotifications() {
  showNotifications.value = !showNotifications.value;
  showUser.value = false;
  if (showNotifications.value) {
    // Lo que llegó con el desplegable cerrado se resalta desde que se abre.
    marcarVistas();
    await loadNotifications();
  }
}

// Los menús desplegables se cierran como cualquier ventana emergente: con un clic fuera de
// ellos, con Escape o al navegar. Antes solo se cerraban volviendo a pulsar su botón.
function cerrarAlHacerClicAfuera(event) {
  if (showNotifications.value && !notificationsWrap.value?.contains(event.target))
    showNotifications.value = false;
  if (showUser.value && !userWrap.value?.contains(event.target)) showUser.value = false;
}
function cerrarConEscape(event) {
  if (event.key !== "Escape") return;
  showNotifications.value = false;
  showUser.value = false;
}
watch(
  () => route.fullPath,
  () => {
    showNotifications.value = false;
    showUser.value = false;
  },
);

let notificationTimer;
onMounted(() => {
  loadNotifications();
  document.addEventListener("pointerdown", cerrarAlHacerClicAfuera);
  document.addEventListener("keydown", cerrarConEscape);
  window.addEventListener("notifications-changed", loadNotifications);
  notificationTimer = window.setInterval(loadNotifications, 30000);
});
onBeforeUnmount(() => {
  document.removeEventListener("pointerdown", cerrarAlHacerClicAfuera);
  document.removeEventListener("keydown", cerrarConEscape);
  window.removeEventListener("notifications-changed", loadNotifications);
  window.clearInterval(notificationTimer);
});
</script>

<template>
  <header class="topbar">
    <div class="topbar-left">
      <button class="icon-btn" aria-label="Alternar menú" @click="toggleMenu">
        <component :is="desktopIcon" :size="21" /></button
      ><AppBreadcrumb />
    </div>
    <form class="global-search" @submit.prevent="search">
      <Search :size="17" /><input
        v-model="query"
        placeholder="Buscar envío, ticket, serial, activo…"
        aria-label="Búsqueda global"
      /><kbd>⌘ K</kbd>
    </form>
    <div class="topbar-actions">
      <div ref="notificationsWrap" class="dropdown-wrap">
        <button
          class="icon-btn notification-button"
          :class="{ 'campana-nueva': campanaAnimada }"
          aria-label="Notificaciones"
          @click="toggleNotifications"
        >
          <Bell :size="20" /><span v-if="notificationCount">{{ notificationCount }}</span></button
        ><NotificationDropdown
          v-if="showNotifications"
          :items="notifications"
          :nuevas="nuevas"
          :apagando="apagando"
        />
      </div>
      <div ref="userWrap" class="dropdown-wrap">
        <button
          class="user-trigger"
          @click="
            showUser = !showUser;
            showNotifications = false;
          "
        >
          <span class="avatar">{{ auth.initials }}</span
          ><span class="user-copy"
            ><strong>{{ auth.displayName }}</strong
            ><small>{{
              auth.affiliateName ? `${auth.roleLabel} · ${auth.affiliateName}` : auth.roleLabel
            }}</small></span
          ></button
        ><UserMenu v-if="showUser" />
      </div>
    </div>
  </header>
</template>
