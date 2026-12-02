<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { AlertTriangle, Bell, CheckCircle2, CircleAlert, Info, X } from "lucide-vue-next";

// Un toast: entra deslizándose, una barra abajo cuenta el tiempo que le queda, se pausa con el
// mouse encima, con el foco dentro o con la pestaña oculta (así no se pierde lo que llegó
// mientras se miraba otra cosa), y se cierra con la X, con su acción o deslizándolo a la derecha.
const props = defineProps({ toast: { type: Object, required: true } });
const emit = defineEmits(["cerrar"]);

const icons = {
  success: CheckCircle2,
  error: CircleAlert,
  warning: CircleAlert,
  info: Info,
  aviso: Bell,
  urgente: AlertTriangle,
};
const conTiempo = computed(() => !props.toast.persistente);

const encima = ref(false);
const enfocado = ref(false);
const oculta = ref(document.hidden);
const arrastrando = ref(false);
const pausado = computed(() => encima.value || enfocado.value || oculta.value || arrastrando.value);

// El tiempo: se descuenta solo mientras corre, para que la pausa no lo consuma.
let restante = props.toast.duracion;
let inicio = 0;
let temporizador = null;
function correr() {
  if (!conTiempo.value || temporizador) return;
  inicio = Date.now();
  temporizador = window.setTimeout(() => emit("cerrar"), Math.max(restante, 0));
}
function detener() {
  if (!temporizador) return;
  window.clearTimeout(temporizador);
  temporizador = null;
  restante -= Date.now() - inicio;
}
watch(pausado, (valor) => (valor ? detener() : correr()));
const alCambiarVisibilidad = () => (oculta.value = document.hidden);
onMounted(() => {
  document.addEventListener("visibilitychange", alCambiarVisibilidad);
  if (!pausado.value) correr();
});
onBeforeUnmount(() => {
  document.removeEventListener("visibilitychange", alCambiarVisibilidad);
  detener();
});

// Deslizar a la derecha para cerrarlo (dedo o mouse). Pasado un tercio del ancho, se va.
const desplazamiento = ref(0);
const ancho = ref(1);
let x0 = null;
let puntero = null;
function alPresionar(evento) {
  if (evento.pointerType === "mouse" && evento.button !== 0) return;
  if (evento.target.closest("button")) return;
  x0 = evento.clientX;
  puntero = evento.pointerId;
  ancho.value = evento.currentTarget.offsetWidth || 1;
}
function alMover(evento) {
  if (x0 === null || evento.pointerId !== puntero) return;
  const dx = evento.clientX - x0;
  if (!arrastrando.value) {
    if (Math.abs(dx) < 6) return;
    arrastrando.value = true;
    evento.currentTarget.setPointerCapture?.(puntero);
  }
  desplazamiento.value = Math.max(0, dx);
}
function alSoltar() {
  if (x0 === null) return;
  x0 = null;
  const seVa = arrastrando.value && desplazamiento.value > ancho.value / 3;
  arrastrando.value = false;
  if (seVa) emit("cerrar");
  else desplazamiento.value = 0;
}
const estiloArrastre = computed(() =>
  desplazamiento.value
    ? {
        transform: `translateX(${desplazamiento.value}px)`,
        opacity: Math.max(0.2, 1 - desplazamiento.value / ancho.value),
      }
    : null,
);

function hacerAccion() {
  props.toast.accion?.alHacer?.();
  emit("cerrar");
}
</script>

<template>
  <div
    class="toast"
    :class="[toast.type, { arrastrando, 'con-titulo': toast.titulo }]"
    :style="estiloArrastre"
    :role="toast.type === 'urgente' ? 'alert' : 'status'"
    @mouseenter="encima = true"
    @mouseleave="encima = false"
    @focusin="enfocado = true"
    @focusout="enfocado = false"
    @pointerdown="alPresionar"
    @pointermove="alMover"
    @pointerup="alSoltar"
    @pointercancel="alSoltar"
  >
    <component :is="icons[toast.type] || Info" :size="19" class="toast-icono" />
    <div class="toast-cuerpo">
      <strong v-if="toast.titulo">{{ toast.titulo }}</strong>
      <p v-if="toast.message">{{ toast.message }}</p>
      <button v-if="toast.accion" type="button" class="toast-accion" @click="hacerAccion">
        {{ toast.accion.texto }}
      </button>
    </div>
    <button type="button" class="toast-cerrar" aria-label="Cerrar aviso" @click="emit('cerrar')">
      <X :size="16" />
    </button>
    <span
      v-if="conTiempo"
      class="toast-barra"
      aria-hidden="true"
      :style="{
        animationDuration: `${toast.duracion}ms`,
        animationPlayState: pausado ? 'paused' : 'running',
      }"
    />
  </div>
</template>
