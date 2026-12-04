<script setup>
import { LogOut } from "lucide-vue-next";
import logoIcono from "@/assets/img/rehabilitacion-icono.webp";
import logoTexto from "@/assets/img/rehabilitacion-texto-blanco.png";
import { useAuthStore } from "@/stores/authStore";
import ToastContainer from "@/components/common/ToastContainer.vue";
import BotonManual from "@/components/common/BotonManual.vue";
import "@/assets/styles/pantalla-movil.css";

// Pantalla para la flota del chofer: una columna, botones grandes y sin menú lateral. Todo lo
// que necesita cabe en "Mis envíos" y en la entrega que abre con el QR.
const auth = useAuthStore();
</script>

<template>
  <div class="chofer-layout">
    <header class="chofer-header">
      <router-link to="/chofer" class="chofer-marca" aria-label="Rehabilitación, ir a mis envíos">
        <span class="chofer-marca-icono"><img :src="logoIcono" alt="" /></span>
        <img class="chofer-marca-texto" :src="logoTexto" alt="" />
      </router-link>
      <span class="chofer-nombre">{{ auth.displayName }}</span>
      <BotonManual variante="movil" />
      <button type="button" class="chofer-salir" @click="auth.logout">
        <LogOut :size="18" /><span class="sr-only">Cerrar sesión</span>
      </button>
    </header>
    <main class="chofer-main"><router-view /></main>
    <ToastContainer />
  </div>
</template>
