<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ArrowLeft, Bell, Menu, PanelLeftClose, Search } from "lucide-vue-next";
import { inicioDe } from "@/config/modulos";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { notificacionService } from "@/services/notificacionService";
import { aPagina, filas } from "@/services/paginacion";
import { useAvisoDeNuevas } from "@/composables/useAvisoDeNuevas";
import { useChequeoDeCampana } from "@/composables/useChequeoDeCampana";
import { REGLAS_POR_OMISION, useReglasStore } from "@/stores/reglasStore";
import { destinoDeVarias, destinoNotificacion } from "@/utils/destinoNotificacion";
import { toastDeLlegadas } from "@/utils/toastDeLlegadas";
import { confirmAction } from "@/utils/confirm";
import {
  inicioDeCarga,
  marcarLeida as marcarLeidaEnServidor,
  marcarTodasLeidas,
  sinLasMarcadas,
} from "@/utils/lecturasEnVuelo";
import AppBreadcrumb from "./AppBreadcrumb.vue";
import BotonManual from "./BotonManual.vue";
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
const router = useRouter();
const desktopIcon = computed(() => (ui.collapsed ? Menu : PanelLeftClose));

// "Volver": en cualquier pantalla que no sea la de inicio del perfil. Regresa a la pantalla
// anterior del sistema; si se entró directo (enlace, recarga, pestaña nueva) y no hay anterior,
// sube un nivel (de /envios/123 a /envios) o, si no hay pantalla arriba, va al inicio.
const inicio = computed(() => inicioDe(auth.perfilNombre));
const puedeVolver = computed(() => ![inicio.value, "/dashboard", "/"].includes(route.path));
function volver() {
  if (window.history.state?.back) return router.back();
  const partes = route.path.split("/").filter(Boolean);
  while (partes.length > 1) {
    partes.pop();
    const arriba = `/${partes.join("/")}`;
    const resuelta = router.resolve(arriba);
    if (resuelta.matched.length && resuelta.name !== "no-encontrado") return router.push(arriba);
  }
  router.push(inicio.value);
}
// El número de la campana es el total de pendientes del servidor, no solo las 10 que se piden.
const totalNotificaciones = ref(0);
const notificationCount = computed(() => totalNotificaciones.value);
// Lo nuevo entre una consulta y otra: suena (si está permitido), mueve la campana, se resalta y,
// con el desplegable cerrado, sale un toast arriba a la derecha con "Ver".
const { registrar, nuevas, apagando, campanaAnimada, marcarVistas } = useAvisoDeNuevas({
  visible: () => showNotifications.value,
  // Varias que se atienden en la misma pantalla (5 por asignar chofer…): "Ver todas" va a esa
  // pantalla; si son de pantallas distintas, a la lista de notificaciones.
  alLlegar: (llegadas, cantidad) =>
    toastDeLlegadas(
      ui,
      llegadas,
      {
        ver: (item) => {
          marcarLeida(item);
          router.push(destinoNotificacion(item, auth.perfilNombre));
        },
        verTodas: (items) =>
          router.push(
            cantidad > items.length ? "/notificaciones" : destinoDeVarias(items, auth.perfilNombre),
          ),
      },
      cantidad,
    ),
});

function toggleMenu() {
  if (window.innerWidth < 1024) ui.mobileOpen = !ui.mobileOpen;
  else ui.toggleSidebar();
}
function search() {
  if (query.value.trim()) ui.notify(`Búsqueda global: ${query.value}`, "info");
}
// La campana trae de a 10. Al bajar hasta el final del desplegable pide 10 más (hasta 100, el
// máximo que da el servidor); al cerrarlo vuelve a 10. Antes llegaban todas de golpe y el panel,
// sin barra, se salía de la pantalla.
const POR_TANDA = 10;
const limite = ref(POR_TANDA);
const cargandoMas = ref(false);
const hayMas = computed(
  () => notifications.value.length < Math.min(totalNotificaciones.value, 100),
);
async function cargarMas() {
  if (cargandoMas.value || !hayMas.value) return;
  cargandoMas.value = true;
  limite.value += POR_TANDA;
  try {
    await loadNotifications();
  } finally {
    cargandoMas.value = false;
  }
}
watch(showNotifications, (abierto) => {
  if (!abierto) limite.value = POR_TANDA;
});
async function loadNotifications() {
  try {
    // La campana muestra un puñado: se pide una página, no el historial completo.
    // Cada perfil ve lo suyo: el Global, todo; Tecnología, los envíos por retirar; la filial y
    // Transportación, las alertas de custodia (chofer sin confirmar, QR vencido, recepción pendiente).
    // Sin las que el usuario ya abrió: el número de la campana es lo que le queda por ver. Las que
    // acaba de abrir se quitan aunque esta carga haya salido antes de que el servidor las guardara.
    const inicio = inicioDeCarga();
    const respuesta = await notificacionService.mias({
      pageSize: limite.value,
      ocultarLeidas: true,
    });
    const lista = filas(respuesta);
    const { items, total } = sinLasMarcadas(
      lista,
      aPagina(respuesta).totalItems || lista.length,
      inicio,
    );
    notifications.value = items;
    totalNotificaciones.value = total;
    registrar(notifications.value, totalNotificaciones.value);
  } catch {
    notifications.value = [];
    totalNotificaciones.value = 0;
  }
}
// Abrir un aviso (tocarlo en la campana o "Ver" en el toast) lo saca de la campana de este
// usuario. Sin esperar al servidor: se quita de la lista y baja el número al instante; si el
// servidor falla, vuelve en la próxima carga. La navegación la hace quien llama, como antes.
function marcarLeida(item) {
  const id = item?.notificacionId;
  if (id == null) return;
  const antes = notifications.value.length;
  notifications.value = notifications.value.filter((n) => n.notificacionId !== id);
  // Solo si estaba en la lista: abrir dos veces el mismo (campana y toast) no baja el número dos.
  if (notifications.value.length < antes)
    totalNotificaciones.value = Math.max(0, totalNotificaciones.value - 1);
  marcarLeidaEnServidor(id);
}
async function marcarTodas() {
  const confirmado = await confirmAction({
    title: "Marcar todas como leídas",
    text: "Las notificaciones dejarán de salir en tu campana. Seguirán en «Ver todas».",
    confirmText: "Marcar todas",
  });
  if (!confirmado) return;
  try {
    // Solo hasta la más nueva de la lista: lo que llegó después todavía no sonó.
    await marcarTodasLeidas(notifications.value);
  } catch (error) {
    ui.notify(
      error.userMessage || "No fue posible marcar las notificaciones como leídas.",
      "error",
    );
  }
  // Lo que haya llegado mientras tanto vuelve a salir.
  await loadNotifications();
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

// Lo que llega se ve en 3 s (10 s en teléfono): un chequeo liviano que solo carga la campana
// completa cuando hay algo nuevo. La carga completa periódica sigue: baja el contador cuando
// un aviso se atiende.
useChequeoDeCampana(loadNotifications);
// La carga completa, con el intervalo de actualización de pantallas de Configuración (leído en cada
// vuelta). No usa useConsultaPeriodica porque esa se pausa con la pestaña oculta, y el aviso nuevo
// tiene que sonar aunque LogiTrack esté detrás de otras ventanas.
const reglas = useReglasStore().reglas;
let notificationTimer;
let desmontada = false;
function programarCarga() {
  window.clearTimeout(notificationTimer);
  if (desmontada) return;
  notificationTimer = window.setTimeout(
    async () => {
      try {
        await loadNotifications();
      } finally {
        programarCarga();
      }
    },
    (reglas.segActualizacionPantallas ?? REGLAS_POR_OMISION.segActualizacionPantallas) * 1000,
  );
}

onMounted(() => {
  loadNotifications();
  document.addEventListener("pointerdown", cerrarAlHacerClicAfuera);
  document.addEventListener("keydown", cerrarConEscape);
  window.addEventListener("notifications-changed", loadNotifications);
  programarCarga();
});
onBeforeUnmount(() => {
  desmontada = true;
  document.removeEventListener("pointerdown", cerrarAlHacerClicAfuera);
  document.removeEventListener("keydown", cerrarConEscape);
  window.removeEventListener("notifications-changed", loadNotifications);
  window.clearTimeout(notificationTimer);
});
</script>

<template>
  <header class="topbar">
    <div class="topbar-left">
      <button class="icon-btn" aria-label="Alternar menú" @click="toggleMenu">
        <component :is="desktopIcon" :size="21" /></button
      ><button
        v-if="puedeVolver"
        type="button"
        class="topbar-volver"
        title="Volver a la pantalla anterior"
        @click="volver"
      >
        <span class="topbar-volver-flecha" aria-hidden="true"><ArrowLeft :size="15" /></span
        ><span class="topbar-volver-texto">Volver</span></button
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
      <!-- Junto a la campana: es donde el usuario ya mira cuando busca ayuda o avisos. -->
      <BotonManual />
      <div ref="notificationsWrap" class="dropdown-wrap">
        <button
          class="icon-btn notification-button"
          :class="{ 'campana-nueva': campanaAnimada }"
          aria-label="Notificaciones"
          @click="toggleNotifications"
        >
          <Bell :size="20" /><span v-if="notificationCount">{{
            notificationCount > 99 ? "99+" : notificationCount
          }}</span></button
        ><NotificationDropdown
          v-if="showNotifications"
          :items="notifications"
          :total="notificationCount"
          :hay-mas="hayMas"
          :cargando-mas="cargandoMas"
          @mas="cargarMas"
          @abrir="marcarLeida"
          @marcar-todas="marcarTodas"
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
