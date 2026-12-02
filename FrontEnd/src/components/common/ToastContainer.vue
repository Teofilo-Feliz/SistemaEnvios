<script setup>
import { useUiStore } from "@/stores/uiStore";
import ToastItem from "./ToastItem.vue";
const ui = useUiStore();
</script>
<template>
  <!-- Arriba a la derecha, debajo de la campana. TransitionGroup: cada toast entra deslizándose
       desde el borde y sale hacia él (clases toast-* en avisos-animados.css). -->
  <TransitionGroup tag="div" name="toast" class="toast-container">
    <ToastItem
      v-for="toast in ui.toasts"
      :key="toast.id"
      :toast="toast"
      @cerrar="ui.removeToast(toast.id)"
    />
  </TransitionGroup>
</template>
