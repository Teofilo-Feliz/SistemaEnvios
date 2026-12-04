<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import { X } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import { MANUAL_VERSION, urlDelManual } from "@/config/manual";

/**
 * El librito del encabezado: abre el manual de usuario del puesto en otra pestaña.
 *
 * El ícono es un libro de verdad (dos tapas y una hoja), y lo que llama la atención es que se
 * hojea. Hay dos momentos:
 *   - Al entrar al sistema (una vez por sesión): el libro pasa tres hojas, dos ondas salen del
 *     botón y se despliega el mensaje "¿Tiene dudas sobre el sistema?". El mensaje se cierra solo
 *     cuando su barra se vacía; con el cursor encima la barra se detiene.
 *   - Mientras el usuario no haya abierto nunca el manual (o lo hayan actualizado, ver
 *     MANUAL_VERSION), el libro pasa una hoja cada pocos segundos. Al abrirlo, se calma.
 */
const props = defineProps({
  // "barra": encabezado principal (con texto). "movil": cabecera de chofer y Trámite (solo ícono).
  variante: { type: String, default: "barra" },
});

const CLAVE_VISTO = "logitrack.manual.visto"; // localStorage: por dispositivo
const CLAVE_SALUDO = "logitrack.manual.saludo"; // sessionStorage: una vez por sesión

const auth = useAuthStore();
const url = computed(() => urlDelManual(auth.perfilNombre));

function leer(almacen, clave, siFalla) {
  try {
    return almacen.getItem(clave);
  } catch {
    return siFalla;
  }
}
function guardar(almacen, clave, valor) {
  try {
    almacen.setItem(clave, valor);
  } catch {
    /* sin almacenamiento: solo dura en esta pantalla */
  }
}

const vistoAntes = leer(localStorage, CLAVE_VISTO, MANUAL_VERSION);
const llamando = ref(vistoAntes !== MANUAL_VERSION);
const actualizado = vistoAntes != null && vistoAntes !== MANUAL_VERSION;
const entrando = ref(false);
const globo = ref(false);
let temporizadores = [];

onMounted(() => {
  if (leer(sessionStorage, CLAVE_SALUDO, "1") === "1") return;
  guardar(sessionStorage, CLAVE_SALUDO, "1");
  // Un respiro para que la pantalla termine de pintar antes de llamar la atención.
  temporizadores = [
    window.setTimeout(() => (entrando.value = true), 700),
    window.setTimeout(() => (globo.value = true), 1300),
    window.setTimeout(() => (entrando.value = false), 3700),
  ];
});
onBeforeUnmount(() => temporizadores.forEach((t) => window.clearTimeout(t)));

function cerrarGlobo() {
  globo.value = false;
}
function abrirManual() {
  llamando.value = false;
  globo.value = false;
  guardar(localStorage, CLAVE_VISTO, MANUAL_VERSION);
}
</script>

<template>
  <div class="manual-wrap" :class="`manual-${props.variante}`">
    <a
      :href="url"
      target="_blank"
      rel="noopener"
      class="boton-manual"
      :class="{ 'manual-llamando': llamando, 'manual-entrando': entrando }"
      title="Manual de usuario: cómo usar el sistema en su puesto"
      aria-label="Abrir el manual de usuario"
      @click="abrirManual"
    >
      <span class="libro" aria-hidden="true"
        ><span class="libro-tapa libro-izq"></span><span class="libro-tapa libro-der"></span
        ><span class="libro-hoja"></span><span class="libro-hoja"></span
        ><span class="libro-hoja"></span></span
      ><span class="boton-manual-texto">Manual</span>
    </a>
    <Transition name="manual-globo">
      <div v-if="globo" class="manual-globo" role="status">
        <button type="button" class="manual-globo-cerrar" aria-label="Cerrar" @click="cerrarGlobo">
          <X :size="15" />
        </button>
        <strong>{{
          actualizado ? "El manual se actualizó" : "¿Tiene dudas sobre el sistema?"
        }}</strong>
        <p>El manual de su puesto está aquí, explicado paso a paso.</p>
        <a :href="url" target="_blank" rel="noopener" class="manual-globo-abrir" @click="abrirManual"
          >Abrir el manual</a
        >
        <span class="manual-globo-tiempo" aria-hidden="true" @animationend="cerrarGlobo"></span>
      </div>
    </Transition>
  </div>
</template>
