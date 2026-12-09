<script setup>
import { nextTick, onBeforeUnmount, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { X } from "lucide-vue-next";
import Interruptor from "@/components/configuracion/Interruptor.vue";
import { usePreferenciaSonido } from "@/composables/useAvisoDeNuevas";

/**
 * Los avisos de Trámite y Archivo sin salir de su pantalla. Antes la campana llevaba a
 * /notificaciones, que vive en el layout general (menú lateral, barra de administración): el
 * usuario saltaba de su pantalla de teléfono a otra aplicación. Aquí se abren encima, como hoja
 * completa en el teléfono y como panel lateral en PC, y al cerrar sigue donde estaba.
 */
const props = defineProps({
  abierto: { type: Boolean, default: false },
  avisos: { type: Array, default: () => [] },
  cargando: { type: Boolean, default: false },
  error: { type: String, default: "" },
  // Ids recién llegados (useAvisoDeNuevas): entran deslizándose y quedan resaltados unos segundos.
  nuevas: { type: Set, default: () => new Set() },
});
// "abrir": tocó un aviso (el layout lo marca leído y lo saca de su campana). "marcar-todas": el
// botón "Marcar todas como leídas".
const emit = defineEmits(["cerrar", "reintentar", "abrir", "marcar-todas"]);
const router = useRouter();
// Trámite y Archivo no pasa por el menú de usuario del sistema: el interruptor de sonido de
// Preferencias vive también aquí, al pie de sus avisos (es la misma preferencia del dispositivo).
const sonido = usePreferenciaSonido();

// Qué es cada aviso para quien camina: el tono dice si hay que moverse, si algo se atrasó o si
// faltó algo. El texto lo pone el servidor; aquí solo se elige la marca.
const TONOS = {
  ENVIO_DISPONIBLE_TRAMITE: "recoger",
  TRAMITE_SIN_RECOGER: "demora",
  TRAMITE_TRASLADO_DEMORADO: "demora",
  TRAMITE_FALTANTE_EN_RECOGIDA: "problema",
  TECNOLOGIA_SIN_CONFIRMAR: "demora",
  TRAMITE_PROBLEMA_EN_TECNOLOGIA: "problema",
};
// Los que se resuelven desde la pantalla de Trámite: tocarlos cierra el panel y lleva al inicio,
// donde está lo que espera en Transportación, lo que va en traslado y lo que Tecnología aún no
// confirma (desde ahí se vuelve a mostrar el QR). El texto dice a qué parte. El problema al recibir
// en Tecnología es informativo, como el faltante: Trámite no tiene nada que hacer con él.
const IR_A = {
  ENVIO_DISPONIBLE_TRAMITE: "Ver por recoger",
  TRAMITE_SIN_RECOGER: "Ver por recoger",
  TRAMITE_TRASLADO_DEMORADO: "Ver en traslado",
  TECNOLOGIA_SIN_CONFIRMAR: "Ver por confirmar",
};
const ACCIONABLES = new Set(Object.keys(IR_A));

function hace(fecha) {
  const minutos = Math.max(0, Math.floor((Date.now() - new Date(fecha).getTime()) / 60000));
  if (minutos < 1) return "Ahora";
  if (minutos < 60) return `Hace ${minutos} min`;
  const horas = Math.floor(minutos / 60);
  if (horas < 24) return `Hace ${horas} h`;
  const dias = Math.floor(horas / 24);
  return dias === 1 ? "Ayer" : `Hace ${dias} días`;
}

// Todos los avisos se tocan. El accionable se marca leído, cierra el panel y lleva a /tramite,
// como antes. El informativo (faltante, problema en Tecnología, copias que el Global le agregue a
// Trámite) no tiene a dónde ir: tocarlo solo lo marca leído y sale de la lista, con el panel
// abierto para seguir leyendo los demás uno por uno.
function tocar(aviso, indice) {
  if (ACCIONABLES.has(aviso.tipo)) {
    emit("abrir", aviso);
    emit("cerrar");
    if (router.currentRoute.value.path !== "/tramite") router.push("/tramite");
    return;
  }
  leer(aviso, indice);
}

// El botón tocado desaparece: el foco pasa al aviso que ocupa su lugar (o al anterior, si era el
// último) y, sin avisos, al botón de cerrar. Así el teclado y el lector de pantalla no se pierden.
const listaAvisos = ref(null);
async function leer(aviso, indice) {
  emit("abrir", aviso);
  await nextTick();
  const botones = listaAvisos.value?.querySelectorAll("button.aviso") ?? [];
  const siguiente = botones[Math.min(indice, botones.length - 1)];
  (siguiente || cerrarBtn.value)?.focus();
}

// Foco: entra al botón de cerrar y vuelve a la campana al salir. Esc cierra.
const cerrarBtn = ref(null);
let previo = null;
function alTeclear(e) {
  if (e.key === "Escape") emit("cerrar");
}
watch(
  () => props.abierto,
  async (abierto) => {
    if (abierto) {
      previo = document.activeElement;
      document.addEventListener("keydown", alTeclear);
      document.body.style.overflow = "hidden";
      await nextTick();
      cerrarBtn.value?.focus();
    } else {
      document.removeEventListener("keydown", alTeclear);
      document.body.style.overflow = "";
      previo?.focus?.();
    }
  },
);
onBeforeUnmount(() => {
  document.removeEventListener("keydown", alTeclear);
  document.body.style.overflow = "";
});
</script>

<template>
  <Transition name="avisos">
    <div v-if="abierto" class="avisos-fondo" @click.self="emit('cerrar')">
      <section class="avisos-panel" role="dialog" aria-modal="true" aria-labelledby="avisos-titulo">
        <header class="avisos-cabecera">
          <h2 id="avisos-titulo">Notificaciones</h2>
          <button
            ref="cerrarBtn"
            type="button"
            class="avisos-cerrar"
            aria-label="Cerrar notificaciones"
            @click="emit('cerrar')"
          >
            <X :size="20" />
          </button>
        </header>

        <div class="avisos-cuerpo">
          <p v-if="cargando && !avisos.length" class="chofer-vacio">Cargando…</p>
          <template v-else-if="error && !avisos.length">
            <p class="chofer-aviso">{{ error }}</p>
            <button type="button" class="chofer-boton secundario" @click="emit('reintentar')">
              Reintentar
            </button>
          </template>
          <p v-else-if="!avisos.length" class="avisos-vacio">
            Sin avisos pendientes. Cuando un chofer entregue equipos en Transportación, te avisamos
            aquí.
          </p>

          <ul v-else ref="listaAvisos" class="avisos-lista">
            <li v-for="(aviso, indice) in avisos" :key="aviso.notificacionId">
              <!-- Todas las tarjetas son botones (clase accionable: cursor, borde al pasar y foco
                   visible). El texto del pie dice qué hace tocarla. -->
              <button
                type="button"
                class="aviso accionable"
                :class="[
                  TONOS[aviso.tipo] || 'informativo',
                  { 'es-nueva': nuevas.has(aviso.notificacionId) },
                ]"
                @click="tocar(aviso, indice)"
              >
                <span class="aviso-titulo">{{ aviso.titulo }}</span>
                <span class="aviso-cuando">{{ hace(aviso.fechaCreacion) }}</span>
                <span class="aviso-mensaje">{{ aviso.mensaje }}</span>
                <span class="aviso-ir">{{ IR_A[aviso.tipo] || "Marcar como leída" }}</span>
              </button>
            </li>
          </ul>
          <!-- Vacía la campana de un toque (pide confirmación). -->
          <button
            v-if="avisos.length"
            type="button"
            class="chofer-boton secundario avisos-marcar-todas"
            @click="emit('marcar-todas')"
          >
            Marcar todas como leídas
          </button>
        </div>

        <footer class="avisos-sonido">
          <div>
            <span class="avisos-sonido-titulo">Sonido de notificaciones</span>
            <small v-if="!sonido.general.value"
              >El sonido está desactivado para todo el sistema por el administrador.</small
            >
            <small v-else>Un tono breve en este dispositivo cuando llega un aviso nuevo.</small>
          </div>
          <Interruptor
            pequeno
            :activo="sonido.general.value && sonido.personal.value"
            :disabled="!sonido.general.value"
            etiqueta="Sonido de notificaciones en este dispositivo"
            @alternar="sonido.cambiar(!sonido.personal.value)"
          />
        </footer>
      </section>
    </div>
  </Transition>
</template>

<style scoped>
.avisos-fondo {
  position: fixed;
  inset: 0;
  z-index: 50;
  background: rgba(16, 35, 48, 0.45);
}
/* Teléfono: hoja completa, la lista ocupa toda la pantalla como el resto de su trabajo. */
.avisos-panel {
  position: absolute;
  inset: 0;
  display: flex;
  flex-direction: column;
  background: #f7f9fa;
}
.avisos-cabecera {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 12px 8px 12px 16px;
  background: var(--topbar);
  color: #fff;
}
.avisos-cabecera h2 {
  margin: 0;
  font-size: 17px;
  font-weight: 600;
}
.avisos-cerrar {
  display: grid;
  place-items: center;
  min-width: 44px;
  min-height: 44px;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: #fff;
}
.avisos-cerrar:focus-visible {
  outline: 2px solid #fff;
  outline-offset: -4px;
}
.avisos-cuerpo {
  flex: 1;
  overflow-y: auto;
  padding: 14px 12px 32px;
}
.avisos-vacio {
  margin: 24px 8px;
  color: var(--muted);
  text-align: center;
  line-height: 1.5;
}
.avisos-lista {
  display: grid;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.avisos-marcar-todas {
  width: 100%;
  margin-top: 12px;
}

/* Un aviso: la franja de la izquierda es su tono; el título y la hora en una línea. */
.aviso {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  gap: 4px 12px;
  width: 100%;
  padding: 12px 14px 12px 16px;
  border: 1px solid var(--border);
  border-left: 4px solid var(--tono);
  border-radius: 10px;
  background: #fff;
  color: inherit;
  font: inherit;
  text-align: left;
}
.aviso.accionable {
  cursor: pointer;
}
.aviso.accionable:hover {
  border-color: var(--tono);
}
.aviso.accionable:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.aviso.recoger {
  --tono: var(--primary);
}
.aviso.demora {
  --tono: #f5c26b;
}
.aviso.problema {
  --tono: #b42318;
}
.aviso.informativo {
  --tono: var(--border);
}
/* Aviso recién llegado: entra deslizándose (keyframes aviso-entra de avisos-animados.css) y queda
   con el fondo claro del tono primario unos segundos; al quitarse la clase, el fondo se desvanece. */
.aviso {
  transition:
    background-color 0.8s ease,
    border-color 0.15s;
}
.aviso.es-nueva {
  background: #e6eef2;
  animation: aviso-entra 0.35s ease-out;
}
.aviso-titulo {
  font-weight: 600;
}

/* Pie: el interruptor de sonido de este dispositivo. */
.avisos-sonido {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 12px 16px calc(12px + env(safe-area-inset-bottom, 0px));
  border-top: 1px solid var(--border);
  background: #fff;
}
.avisos-sonido > div {
  display: grid;
  gap: 2px;
  min-width: 0;
}
.avisos-sonido-titulo {
  font-weight: 600;
  font-size: 14px;
}
.avisos-sonido small {
  color: var(--muted);
  font-size: 13px;
  line-height: 1.35;
}
.aviso-cuando {
  color: var(--muted);
  font-size: 13px;
  white-space: nowrap;
}
.aviso-mensaje {
  grid-column: 1 / -1;
  color: var(--ink);
  font-size: 14px;
  line-height: 1.45;
}
.aviso-ir {
  grid-column: 1 / -1;
  margin-top: 4px;
  color: var(--primary);
  font-size: 14px;
  font-weight: 600;
}

/* PC y tableta: panel a la derecha, la pantalla de trabajo sigue a la vista detrás. */
@media (min-width: 600px) {
  .avisos-panel {
    inset: 0 0 0 auto;
    width: min(420px, 100%);
    box-shadow: -8px 0 24px rgba(16, 35, 48, 0.18);
  }
  .avisos-cabecera {
    min-height: 68px;
    padding-left: 20px;
  }
  .avisos-cuerpo {
    padding: 16px 16px 32px;
  }
}

/* Entrada: el panel se desliza desde su borde (abajo en el teléfono, derecha en PC). */
.avisos-enter-active,
.avisos-leave-active {
  transition: background-color 0.2s ease;
}
.avisos-enter-active .avisos-panel,
.avisos-leave-active .avisos-panel {
  transition: transform 0.22s ease;
}
.avisos-enter-from,
.avisos-leave-to {
  background-color: transparent;
}
.avisos-enter-from .avisos-panel,
.avisos-leave-to .avisos-panel {
  transform: translateY(100%);
}
@media (min-width: 600px) {
  .avisos-enter-from .avisos-panel,
  .avisos-leave-to .avisos-panel {
    transform: translateX(100%);
  }
}
@media (prefers-reduced-motion: reduce) {
  .avisos-enter-active,
  .avisos-leave-active,
  .avisos-enter-active .avisos-panel,
  .avisos-leave-active .avisos-panel,
  .aviso {
    transition: none;
  }
  .aviso.es-nueva {
    animation: none;
  }
}
</style>
