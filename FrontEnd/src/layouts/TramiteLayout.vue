<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useRoute } from "vue-router";
import { ArrowLeft, Bell, LogOut } from "lucide-vue-next";
import logoIcono from "@/assets/img/rehabilitacion-icono.webp";
import logoTexto from "@/assets/img/rehabilitacion-texto-blanco.png";
import { useAuthStore } from "@/stores/authStore";
import { notificacionService } from "@/services/notificacionService";
import { aPagina, filas } from "@/services/paginacion";
import { useAvisoDeNuevas } from "@/composables/useAvisoDeNuevas";
import { CHEQUEO_TELEFONO_MS, useChequeoDeCampana } from "@/composables/useChequeoDeCampana";
import { REGLAS_POR_OMISION, useReglasStore } from "@/stores/reglasStore";
import { useUiStore } from "@/stores/uiStore";
import { toastDeLlegadas } from "@/utils/toastDeLlegadas";
import { confirmAction } from "@/utils/confirm";
import {
  inicioDeCarga,
  marcarLeida as marcarLeidaEnServidor,
  marcarTodasLeidas,
  sinLasMarcadas,
} from "@/utils/lecturasEnVuelo";
import BotonManual from "@/components/common/BotonManual.vue";
import PanelAvisos from "@/components/tramite/PanelAvisos.vue";
import ToastContainer from "@/components/common/ToastContainer.vue";
import "@/assets/styles/pantalla-movil.css";
import "@/assets/styles/pantalla-tramite.css";

// Trámite y Archivo trabaja desde el teléfono, entre Transportación y Tecnología: la misma
// pantalla de una columna que el chofer. La campana abre sus avisos encima de la pantalla
// (PanelAvisos), sin llevarlo al layout general del sistema.
const auth = useAuthStore();
const route = useRoute();

// Los avisos se traen como en AppTopbar: al entrar, cada tanto (el intervalo de actualización de
// Configuración), al cambiar de pantalla y
// cuando otra pantalla avisa que cambiaron. La misma lista alimenta el número y el panel.
const lista = ref([]);
const total = ref(0);
const cargandoAvisos = ref(false);
const errorAvisos = ref("");
const panelAbierto = ref(false);
// Lo nuevo entre una consulta y otra, igual que en la campana del sistema. El "Ver" del toast
// abre el panel de avisos: Trámite y Archivo trabaja desde ahí, no desde el detalle del envío.
const ui = useUiStore();
const { registrar, nuevas, campanaAnimada, marcarVistas } = useAvisoDeNuevas({
  visible: () => panelAbierto.value,
  alLlegar: (llegadas, cantidad) =>
    toastDeLlegadas(
      ui,
      llegadas,
      { ver: () => abrirPanel(), verTodas: () => abrirPanel() },
      cantidad,
    ),
});
async function contarAvisos() {
  cargandoAvisos.value = true;
  try {
    // Sin los que el usuario ya abrió, como la campana del sistema. Los que acaba de abrir se
    // quitan aunque esta carga haya salido antes de que el servidor los guardara.
    const inicio = inicioDeCarga();
    const respuesta = await notificacionService.mias({ pageSize: 20, ocultarLeidas: true });
    const traidas = filas(respuesta);
    const limpio = sinLasMarcadas(traidas, aPagina(respuesta).totalItems || traidas.length, inicio);
    lista.value = limpio.items;
    total.value = limpio.total;
    registrar(lista.value, total.value);
    errorAvisos.value = "";
  } catch (e) {
    errorAvisos.value = e.userMessage || "No fue posible cargar las notificaciones.";
  } finally {
    cargandoAvisos.value = false;
  }
}
const avisos = computed(() => total.value);
const etiquetaCampana = computed(() =>
  avisos.value ? `Notificaciones (${avisos.value})` : "Notificaciones",
);
function abrirPanel() {
  panelAbierto.value = true;
  // Lo que llegó con el panel cerrado se resalta desde ahora; lo que llegue con él abierto,
  // desde que llega (registrar lo sabe por `visible`).
  marcarVistas();
  contarAvisos();
}
// Abrir un aviso del panel lo saca de la campana de este usuario, igual que en la del sistema:
// se quita y baja el número al instante; si el servidor falla, vuelve en la próxima carga. El
// "Ver" del toast no lo marca: abre el panel, y el aviso tiene que estar ahí para tocarlo.
function marcarLeida(aviso) {
  const id = aviso?.notificacionId;
  if (id == null) return;
  const antes = lista.value.length;
  lista.value = lista.value.filter((n) => n.notificacionId !== id);
  if (lista.value.length < antes) total.value = Math.max(0, total.value - 1);
  marcarLeidaEnServidor(id);
}
async function marcarTodas() {
  const confirmado = await confirmAction({
    title: "Marcar todas como leídas",
    text: "Las notificaciones dejarán de salir en tu campana.",
    confirmText: "Marcar todas",
  });
  if (!confirmado) return;
  try {
    // Solo hasta la más nueva de la lista: lo que llegó después todavía no sonó.
    await marcarTodasLeidas(lista.value);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible marcar las notificaciones como leídas.", "error");
  }
  // Lo que haya llegado mientras tanto vuelve a salir.
  await contarAvisos();
}
watch(
  () => route.path,
  () => {
    panelAbierto.value = false;
    contarAvisos();
  },
);

// Trámite y Archivo trabaja desde el teléfono, caminando entre áreas: cada 10 s basta y ahorra
// datos móviles. Solo carga los avisos completos cuando llegó algo.
useChequeoDeCampana(contarAvisos, CHEQUEO_TELEFONO_MS);
// La carga completa, con el intervalo de actualización de pantallas de Configuración (leído en cada
// vuelta). No usa useConsultaPeriodica porque esa se pausa con la pestaña oculta, y el aviso nuevo
// tiene que sonar aunque la pantalla esté en segundo plano.
const reglas = useReglasStore().reglas;
let temporizador;
let desmontada = false;
function programarCarga() {
  window.clearTimeout(temporizador);
  if (desmontada) return;
  temporizador = window.setTimeout(
    async () => {
      try {
        await contarAvisos();
      } finally {
        programarCarga();
      }
    },
    (reglas.segActualizacionPantallas ?? REGLAS_POR_OMISION.segActualizacionPantallas) * 1000,
  );
}

onMounted(() => {
  contarAvisos();
  window.addEventListener("notifications-changed", contarAvisos);
  programarCarga();
});
onBeforeUnmount(() => {
  desmontada = true;
  window.removeEventListener("notifications-changed", contarAvisos);
  window.clearTimeout(temporizador);
});
</script>

<template>
  <div class="chofer-layout tramite-layout">
    <header class="chofer-header">
      <router-link to="/tramite" class="chofer-marca" aria-label="Rehabilitación, ir al inicio">
        <span class="chofer-marca-icono"><img :src="logoIcono" alt="" /></span>
        <img class="chofer-marca-texto" :src="logoTexto" alt="" />
      </router-link>
      <span class="chofer-nombre">{{ auth.displayName }}</span>
      <!-- El superadministrador tiene todo el sistema: necesita volver a él, no cerrar sesión. -->
      <router-link
        v-if="auth.esGlobal"
        to="/dashboard"
        class="chofer-salir"
        aria-label="Volver al sistema"
      >
        <ArrowLeft :size="18" />
      </router-link>
      <BotonManual variante="movil" />
      <!-- El contador usa la misma clase que la campana del menú principal (notification-button). -->
      <button
        type="button"
        class="chofer-salir notification-button"
        :class="{ 'campana-nueva': campanaAnimada }"
        :aria-label="etiquetaCampana"
        aria-haspopup="dialog"
        :aria-expanded="panelAbierto"
        @click="abrirPanel"
      >
        <Bell :size="18" /><span v-if="avisos" aria-hidden="true">{{
          avisos > 99 ? "99+" : avisos
        }}</span>
      </button>
      <button type="button" class="chofer-salir" @click="auth.logout">
        <LogOut :size="18" /><span class="sr-only">Cerrar sesión</span>
      </button>
    </header>
    <main class="chofer-main"><router-view /></main>
    <PanelAvisos
      :abierto="panelAbierto"
      :avisos="lista"
      :nuevas="nuevas"
      :cargando="cargandoAvisos"
      :error="errorAvisos"
      @cerrar="panelAbierto = false"
      @reintentar="contarAvisos"
      @abrir="marcarLeida"
      @marcar-todas="marcarTodas"
    />
    <ToastContainer />
  </div>
</template>

<style scoped>
/* Hasta 420 px (teléfonos comunes de 375-414) el logo en texto dejaba el nombre del usuario en puntos suspensivos: aquí, donde la
   cabecera lleva además la campana, queda solo el ícono desde ese ancho. */
@media (max-width: 420px) {
  .chofer-marca-texto {
    display: none;
  }
}
</style>
