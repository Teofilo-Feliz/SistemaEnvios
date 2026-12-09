<script setup>
import { computed, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import logoIcono from "@/assets/img/rehabilitacion-icono.webp";
import logoTexto from "@/assets/img/rehabilitacion-texto-blanco.png";
import { BarChart3, ChevronDown, CircleGauge, Search, X } from "lucide-vue-next";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { grupoVisible, inicioDe, rutaPermitida, veDashboard } from "@/config/modulos";
import { GRUPOS } from "@/config/menu";
const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const groups = computed(() =>
  GRUPOS.filter((g) => grupoVisible(auth.perfilNombre, g.key) && auth.can(g.permission)),
);
// Una opción se ve con su permiso y, si lleva `global`, solo para (true) o fuera de (false) el
// superadministrador: dos opciones con el mismo nombre que llevan a pantallas distintas.
const visibleItem = (i) =>
  auth.can(i.permission) && (i.global === undefined || i.global === auth.esGlobal);
// Con un solo grupo (la filial) no hay nada que plegar: queda siempre abierto con sus opciones.
const unicoGrupo = computed(() => groups.value.length === 1);
const abierto = (key) => unicoGrupo.value || buscando.value || opened.value.includes(key);
// Quien no abre /dashboard (la filial) tiene su propio tablero: "Dashboard" lleva directo a él,
// en vez de pasar por /dashboard y que el guardián lo redirija.
const inicio = computed(() => inicioDe(auth.perfilNombre));
const destinoDashboard = computed(() =>
  rutaPermitida(auth.perfilNombre, "/dashboard") ? "/dashboard" : inicioDe(auth.perfilNombre),
);
// Buscador del menú: filtra por el nombre de la opción o del módulo, sin importar mayúsculas ni
// tildes ("recepcion" encuentra "Recepción del chofer"). Si coincide el módulo, se ven todas sus
// opciones; si coincide una opción, se ve en su módulo, que se abre solo mientras se busca.
const busqueda = ref("");
const sinTildes = (texto) =>
  String(texto || "")
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .trim();
const termino = computed(() => sinTildes(busqueda.value));
const buscando = computed(() => termino.value.length > 0);
const verDashboard = computed(
  () => veDashboard(auth.perfilNombre) && (!buscando.value || "dashboard".includes(termino.value)),
);
const gruposFiltrados = computed(() =>
  groups.value
    .map((g) => {
      const items = g.items.filter(visibleItem);
      if (!buscando.value || sinTildes(g.label).includes(termino.value)) return { ...g, items };
      return { ...g, items: items.filter((i) => sinTildes(i.label).includes(termino.value)) };
    })
    .filter((g) => g.items.length),
);
const sinResultados = computed(
  () => buscando.value && !verDashboard.value && !gruposFiltrados.value.length,
);
// Enter abre la primera opción encontrada.
function abrirPrimero() {
  const destino = verDashboard.value
    ? destinoDashboard.value
    : gruposFiltrados.value[0]?.items[0]?.to;
  if (!destino) return;
  router.push(destino);
  busqueda.value = "";
  ui.mobileOpen = false;
}
const opened = ref(JSON.parse(localStorage.getItem("sidebar_groups") || '["envios"]'));
function toggle(key) {
  if (unicoGrupo.value) return;
  opened.value = opened.value.includes(key)
    ? opened.value.filter((item) => item !== key)
    : [...opened.value, key];
  localStorage.setItem("sidebar_groups", JSON.stringify(opened.value));
}
function active(to) {
  // Se compara la ruta y no fullPath: las pantallas ya no se distinguen por query, y
  // comparar la query completa dejaba de marcar el activo en cuanto la URL llevaba un filtro.
  return route.path === to;
}
</script>
<template>
  <aside class="sidebar" :class="{ open: ui.mobileOpen }">
    <div class="sidebar-brand">
      <!-- Ícono y nombre van separados: el nombre se usa en blanco sobre el azul del menú y,
           con el menú colapsado, se oculta y queda solo el ícono. -->
      <!-- El logo lleva al inicio del perfil (el mismo al que se llega al entrar). -->
      <RouterLink
        :to="inicio"
        class="sidebar-brand-link"
        aria-label="Rehabilitación, ir al inicio"
        @click="ui.mobileOpen = false"
      >
        <div class="brand-mark"><img :src="logoIcono" alt="" /></div>
        <div class="brand-logo"><img :src="logoTexto" alt="" /></div>
      </RouterLink>
      <button class="icon-btn mobile-only" @click="ui.mobileOpen = false">
        <X :size="20" />
      </button>
    </div>
    <div v-if="!ui.collapsed" class="sidebar-buscar">
      <Search :size="15" aria-hidden="true" />
      <input
        v-model="busqueda"
        type="search"
        placeholder="Buscar en el menú…"
        aria-label="Buscar en el menú"
        @keydown.enter.prevent="abrirPrimero"
        @keydown.esc="busqueda = ''"
      />
    </div>
    <nav class="sidebar-nav" aria-label="Navegación principal">
      <p v-if="sinResultados" class="sidebar-sin-resultados">
        Nada en el menú con «{{ busqueda.trim() }}».
      </p>
      <RouterLink
        v-if="verDashboard"
        class="nav-main"
        :to="destinoDashboard"
        title="Dashboard"
        @click="ui.mobileOpen = false"
        ><CircleGauge :size="19" /><span>Dashboard</span></RouterLink
      ><template v-for="group in gruposFiltrados" :key="group.key"
        ><div class="nav-group">
          <button class="nav-group-button" :title="group.label" @click="toggle(group.key)">
            <component :is="group.icon" :size="19" /><span>{{ group.label }}</span
            ><ChevronDown
              v-if="!unicoGrupo"
              class="nav-chevron"
              :class="{ rotated: abierto(group.key) }"
              :size="15"
            />
          </button>
          <div v-show="abierto(group.key) && !ui.collapsed" class="nav-submenu">
            <RouterLink
              v-for="item in group.items"
              :key="item.to"
              :to="item.to"
              :class="{ active: active(item.to) }"
              @click="
                ui.mobileOpen = false;
                busqueda = '';
              "
              ><component :is="item.icon" v-if="item.icon" :size="16" aria-hidden="true" /><span>{{
                item.label
              }}</span></RouterLink
            >
          </div>
        </div></template
      >
    </nav>
    <div class="sidebar-footer"><BarChart3 :size="17" /><span>LogiTrack · 2026</span></div>
  </aside>
</template>

<style scoped>
/* El logo es un enlace al inicio: ícono y nombre juntos, con el mismo espacio que tenían en la
   cabecera del menú. Con el menú colapsado sigue visible solo el ícono (main.css). */
.sidebar-brand-link {
  display: flex;
  align-items: center;
  gap: 11px;
  min-width: 0;
  border-radius: 6px;
}
.sidebar-brand-link:focus-visible {
  outline: 2px solid #fff;
  outline-offset: 3px;
}
</style>
