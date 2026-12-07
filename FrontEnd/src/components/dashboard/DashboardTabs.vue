<script setup>
import { nextTick, onBeforeUnmount, onMounted, ref, watch } from "vue";

// Las pestañas las decide la pantalla: dependen del perfil (Global ve "Vista global"; los demás,
// "Vista de grupo"). Antes eran fijas y no cambiaban nada.
const props = defineProps({
  modelValue: { type: String, default: "grupo" },
  tabs: { type: Array, required: true },
});
const emit = defineEmits(["update:modelValue"]);

// La barra bajo la pestaña activa se desliza hasta la nueva al cambiar: así se ve de dónde
// a dónde se movió la vista. Se mide el botón real porque cada etiqueta tiene su ancho.
const nav = ref(null);
const indicador = ref({ left: 0, width: 0 });
function medir() {
  const activo = nav.value?.querySelector("button.active");
  if (activo) indicador.value = { left: activo.offsetLeft, width: activo.offsetWidth };
}
watch(
  () => props.modelValue,
  () => nextTick(medir),
);
onMounted(() => {
  medir();
  window.addEventListener("resize", medir);
  // Inter llega desde Google Fonts: al cargar, las etiquetas cambian de ancho.
  document.fonts?.ready.then(medir);
});
onBeforeUnmount(() => window.removeEventListener("resize", medir));
</script>
<template>
  <nav ref="nav" class="dashboard-tabs" aria-label="Vistas del tablero">
    <button
      v-for="tab in tabs"
      :key="tab.key"
      :class="{ active: modelValue === tab.key }"
      :aria-current="modelValue === tab.key ? 'page' : undefined"
      type="button"
      @click="emit('update:modelValue', tab.key)"
    >
      {{ tab.label }}
    </button>
    <span
      class="dashboard-tabs-indicator"
      aria-hidden="true"
      :style="{ transform: `translateX(${indicador.left}px)`, width: `${indicador.width}px` }"
    ></span>
  </nav>
</template>
