<script setup>
import { computed, ref } from "vue";
import { useRoute } from "vue-router";
import logoIcono from "@/assets/img/rehabilitacion-icono.webp";
import logoTexto from "@/assets/img/rehabilitacion-texto-blanco.png";
import { ChevronDown, CircleGauge, X } from "lucide-vue-next";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { grupoVisible, inicioDe, rutaPermitida } from "@/config/modulos";
import { GRUPOS } from "@/config/menu";
const route = useRoute();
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
const abierto = (key) => unicoGrupo.value || opened.value.includes(key);
// Quien no abre /dashboard (la filial) tiene su propio tablero: "Dashboard" lleva directo a él,
// en vez de pasar por /dashboard y que el guardián lo redirija.
const destinoDashboard = computed(() =>
  rutaPermitida(auth.perfilNombre, "/dashboard") ? "/dashboard" : inicioDe(auth.perfilNombre),
);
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
      <div class="brand-mark"><img :src="logoIcono" alt="" /></div>
      <div class="brand-logo"><img :src="logoTexto" alt="Rehabilitación" /></div>
      <button class="icon-btn mobile-only" @click="ui.mobileOpen = false">
        <X :size="20" />
      </button>
    </div>
    <nav class="sidebar-nav" aria-label="Navegación principal">
      <RouterLink
        class="nav-main"
        :to="destinoDashboard"
        title="Dashboard"
        @click="ui.mobileOpen = false"
        ><CircleGauge :size="19" /><span>Dashboard</span></RouterLink
      ><template v-for="group in groups" :key="group.key"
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
              v-for="item in group.items.filter(visibleItem)"
              :key="item.to"
              :to="item.to"
              :class="{ active: active(item.to) }"
              @click="ui.mobileOpen = false"
              >{{ item.label }}</RouterLink
            >
          </div>
        </div></template
      >
    </nav>
    <div class="sidebar-footer"><BarChart3 :size="17" /><span>LogiTrack · 2026</span></div>
  </aside>
</template>
