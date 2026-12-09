<script setup>
import { computed } from "vue";

/**
 * Cuánto lleva el envío en su etapa, cuando ya pasó el tiempo objetivo que el Global puso en
 * Configuración (Tiempos por etapa): "Atención · 5 h" o "Atrasado · 2 d". Si va a tiempo, o la
 * etapa no tiene tiempos, el servidor manda `semaforo` null y no se muestra nada.
 *
 * Las horas llegan enteras y ya contadas por el servidor (laborales si el horario laboral está
 * encendido). Desde 24 h se dicen en días completos, redondeando hacia abajo: 47 h son "1 d".
 * Los colores son los tonos de advertencia y peligro que ya usan las etiquetas de estado.
 */
const props = defineProps({
  /** "ATENCION" | "ATRASADO" | null */
  semaforo: { type: String, default: null },
  horas: { type: Number, default: null },
});

const NIVELES = {
  ATENCION: { texto: "Atención", tono: "warning" },
  ATRASADO: { texto: "Atrasado", tono: "danger" },
};
const nivel = computed(() => NIVELES[props.semaforo] || null);
const tiempo = computed(() => {
  if (props.horas == null || props.horas < 0) return "";
  return props.horas >= 24 ? `${Math.floor(props.horas / 24)} d` : `${props.horas} h`;
});
const titulo = computed(() =>
  props.horas == null
    ? "Pasó el tiempo objetivo de esta etapa"
    : `Lleva ${props.horas} ${props.horas === 1 ? "hora" : "horas"} en esta etapa`,
);
</script>

<template>
  <span
    v-if="nivel"
    class="status-badge etiqueta-semaforo"
    :class="`tone-${nivel.tono}`"
    :title="titulo"
    ><i />{{ nivel.texto }}<template v-if="tiempo"> · {{ tiempo }}</template></span
  >
</template>
