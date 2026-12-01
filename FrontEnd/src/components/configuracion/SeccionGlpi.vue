<script setup>
import { onMounted, ref, watch } from "vue";
import { CheckCircle2, CircleAlert, RefreshCw } from "lucide-vue-next";
import Pagination from "@/components/common/Pagination.vue";
import Interruptor from "./Interruptor.vue";
import { configuracionService, EVENTO_GLPI_CAMBIADA } from "@/services/configuracionService";
import { aPagina } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { avisar, confirmAction, escapeHtml } from "@/utils/confirm";
import { fechaHora } from "@/utils/fechas";
import FilaTiempo from "./FilaTiempo.vue";
import { pedirNombre } from "./pedirNombre";

/**
 * Validación de tickets con GLPI. Apagarla es para cuando GLPI está caído y la operación no puede
 * detenerse: los equipos entran sin consultar y quedan marcados. Encendida de nuevo, la lista de
 * abajo los revalida uno por uno o todos a la vez.
 */
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const estado = ref(null);
const cambiando = ref(false);
const pagina = ref({ items: [], totalItems: 0 });
const page = ref(1);
const pageSize = 10;
const cargandoLista = ref(false);
const validando = ref(null);

async function cargarEstado() {
  try {
    estado.value = (await configuracionService.glpi()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible consultar la validación con GLPI.", "error");
  }
}

async function cargarLista() {
  cargandoLista.value = true;
  try {
    pagina.value = aPagina(
      await configuracionService.ticketsSinValidar({ page: page.value, pageSize }),
    );
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los tickets sin validar.", "error");
  } finally {
    cargandoLista.value = false;
  }
}

async function cargar() {
  await Promise.all([cargarEstado(), cargarLista()]);
}

/** Avisa al resto de la pantalla (lista de secciones, aviso superior) que algo cambió. */
function avisarCambio() {
  emit("cambio");
  window.dispatchEvent(new CustomEvent(EVENTO_GLPI_CAMBIADA));
}

async function alternar() {
  const encender = !estado.value.activa;
  const html = encender
    ? "<p>Los equipos nuevos vuelven a comprobarse en GLPI antes de entrar a un envío.</p><p>Los que entraron sin validar siguen marcados hasta que los valide desde esta pantalla.</p>"
    : "<p>Mientras esté apagada, los equipos se agregan <strong>sin consultar GLPI</strong> y sus datos se escriben a mano.</p><p>Cada ticket queda marcado como <em>sin validar</em> y quienes crean envíos verán un aviso. Úselo solo si GLPI no está disponible.</p>";
  if (
    !(await confirmAction({
      title: encender ? "¿Encender la validación con GLPI?" : "¿Apagar la validación con GLPI?",
      html,
      icon: encender ? "question" : "warning",
      confirmText: encender ? "Encender" : "Apagar",
    }))
  )
    return;
  cambiando.value = true;
  try {
    await configuracionService.cambiarGlpi(encender);
    ui.notify(
      encender ? "Validación con GLPI encendida." : "Validación con GLPI apagada.",
      "success",
    );
    avisarCambio();
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar la validación.", "error");
  } finally {
    cambiando.value = false;
  }
}

async function validarUno(fila) {
  validando.value = fila.envioEquipoId;
  try {
    const { data } = await configuracionService.revalidarTicket(fila.envioEquipoId);
    if (data.validado) ui.notify(`Ticket ${data.numeroTicket} validado.`, "success");
    else ui.notify(data.motivo || `GLPI rechazó el ticket ${data.numeroTicket}.`, "warning");
    avisarCambio();
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible validar el ticket.", "error");
  } finally {
    validando.value = null;
  }
}

async function validarTodos() {
  if (
    !(await confirmAction({
      title: "¿Validar todos los tickets?",
      text: "Se consultará GLPI por cada ticket pendiente. Los que GLPI acepte dejan de estar marcados; los rechazados quedan con el motivo.",
      confirmText: "Validar todos",
    }))
  )
    return;
  validando.value = "todos";
  try {
    const { data } = await configuracionService.revalidarTodos();
    const validados = data.filter((x) => x.validado).length;
    const rechazados = data.filter((x) => !x.validado);
    avisarCambio();
    await cargar();
    const quedan = pagina.value.totalItems;
    const lista = rechazados
      .map(
        (x) => `<li><strong>${escapeHtml(x.numeroTicket)}</strong>: ${escapeHtml(x.motivo)}</li>`,
      )
      .join("");
    await avisar({
      title: "Validación terminada",
      icon: rechazados.length ? "warning" : "success",
      html: `<p>${validados} validado(s) y ${rechazados.length} rechazado(s) por GLPI.</p>${
        lista ? `<ul style="text-align:left">${lista}</ul>` : ""
      }${quedan ? `<p>Quedan ${quedan} por validar.</p>` : ""}`,
    });
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible validar los tickets.", "error");
  } finally {
    validando.value = null;
  }
}

const equipoDe = (t) => [t.marca, t.modelo].filter(Boolean).join(" ") || "Equipo sin datos";

/** Para un ticket que GLPI rechazó: se escribe el número correcto y se comprueba antes de guardar. */
async function corregir(t) {
  const nuevo = await pedirNombre({
    title: `Corregir el ticket #${t.numeroTicket}`,
    actual: t.numeroTicket,
    ayuda: "Escriba el número correcto. Se comprobará en GLPI antes de guardarlo.",
    maximo: 50,
  });
  if (!nuevo) return;
  validando.value = t.envioEquipoId;
  try {
    await configuracionService.corregirTicket(t.envioEquipoId, nuevo);
    ui.notify(`Ticket corregido a #${nuevo} y validado.`, "success");
    avisarCambio();
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible corregir el ticket.", "error");
  } finally {
    validando.value = null;
  }
}

// Los tiempos de la integración. Son parámetros como los de alertas: quedan en el historial.
const TIEMPOS = {
  SEG_ESPERA_GLPI: {
    titulo: "Espera máxima por consulta",
    ayuda:
      "Cuánto se espera a la mesa de ayuda antes de decir que no responde. Más corto: la gente sabe antes que está caída.",
    aplica: "Aplica en menos de un minuto, sin reiniciar.",
  },
  SEG_PAUSA_GLPI: {
    titulo: "Pausa tras fallos seguidos",
    ayuda:
      "Si la mesa de ayuda falla varias veces seguidas, durante este tiempo no se le pregunta y se responde al instante que no está disponible.",
    aplica: "Aplica en menos de un minuto, sin reiniciar.",
  },
  MIN_INTERVALO_REVALIDACION_GLPI: {
    titulo: "Validación automática",
    ayuda:
      "Cada cuánto el sistema comprueba solo los tickets que entraron sin validar. Con la validación apagada, en cada vuelta pregunta si la mesa de ayuda ya responde y le avisa en la campana.",
    aplica: "Aplica desde la próxima vuelta del proceso automático.",
  },
  DIAS_REVALIDACION_RECHAZO_GLPI: {
    titulo: "Espera tras un rechazo",
    ayuda:
      "Si GLPI dice que un ticket no es válido, el sistema espera este tiempo antes de volver a consultarlo solo, por si lo corrigieron en la mesa de ayuda.",
    aplica: "Aplica desde la próxima vuelta del proceso automático.",
  },
};

async function alGuardarTiempo() {
  emit("cambio");
  await cargarEstado();
}

watch(page, cargarLista);
onMounted(cargar);
</script>

<template>
  <div v-if="!estado" class="cfg-block"><div class="cfg-empty">Cargando…</div></div>
  <template v-else>
    <div class="cfg-block">
      <div class="cfg-hero" :class="{ 'is-off': !estado.activa }">
        <div>
          <h3 v-if="estado.activa">Los tickets se comprueban en GLPI</h3>
          <h3 v-else>Los equipos entran sin comprobar el ticket</h3>
          <p v-if="estado.activa">
            Al agregar un equipo a un envío, el sistema confirma en GLPI que el ticket existe y
            tiene un solo equipo.
          </p>
          <p v-else>
            Apagada<template v-if="estado.desde"> desde el {{ fechaHora(estado.desde) }}</template
            ><template v-if="estado.cambiadoPor"> por {{ estado.cambiadoPor }}</template
            >. Cada ticket nuevo queda marcado para validarlo cuando GLPI vuelva.
          </p>
        </div>
        <div class="cfg-hero-state">
          <span>{{ estado.activa ? "Encendida" : "Apagada" }}</span>
          <Interruptor
            :activo="estado.activa"
            :disabled="cambiando"
            etiqueta="Validación de tickets con GLPI"
            @alternar="alternar"
          />
        </div>
      </div>
    </div>

    <div v-if="estado.tiempos?.length" class="cfg-block">
      <div class="cfg-block-head">
        <div>
          <h3>Tiempos</h3>
          <p>Cuánto se espera a la mesa de ayuda y cada cuánto se revisa sola.</p>
        </div>
      </div>
      <FilaTiempo
        v-for="t in estado.tiempos"
        :key="t.codigo"
        :parametro="t"
        :titulo="TIEMPOS[t.codigo]?.titulo || t.codigo"
        :ayuda="TIEMPOS[t.codigo]?.ayuda"
        :aplica="TIEMPOS[t.codigo]?.aplica"
        @guardado="alGuardarTiempo"
      />
    </div>

    <div class="cfg-block">
      <div class="cfg-block-head">
        <div>
          <h3>Tickets por validar</h3>
          <p v-if="pagina.totalItems">
            {{ pagina.totalItems }} equipo(s) entraron con la validación apagada.
          </p>
          <p v-else>Ninguno pendiente.</p>
        </div>
        <div class="cabecera-acciones">
          <button
            type="button"
            class="cfg-icon-btn"
            title="Actualizar"
            aria-label="Actualizar"
            :disabled="cargandoLista"
            @click="cargar"
          >
            <RefreshCw :size="15" />
          </button>
          <button
            v-if="pagina.totalItems"
            type="button"
            class="btn btn-primary"
            :disabled="!estado.activa || validando !== null"
            @click="validarTodos"
          >
            <CheckCircle2 :size="15" />
            {{ validando === "todos" ? "Validando…" : "Validar todos" }}
          </button>
        </div>
      </div>

      <div v-if="!estado.activa && pagina.totalItems" class="aviso-encender">
        Encienda la validación para poder comprobar estos tickets en GLPI.
      </div>

      <div v-if="cargandoLista && !pagina.items.length" class="cfg-empty">Cargando…</div>
      <div v-else-if="!pagina.items.length" class="cfg-empty">
        <strong>Todo validado</strong>
        Todos los tickets de los envíos fueron comprobados en GLPI.
      </div>
      <ul v-else class="cfg-list">
        <li v-for="t in pagina.items" :key="t.envioEquipoId" class="cfg-item">
          <div class="ticket">#{{ t.numeroTicket }}</div>
          <div class="cfg-item-main">
            <span class="cfg-item-name">{{ equipoDe(t) }}</span>
            <span class="cfg-item-sub">
              Envío
              <RouterLink :to="`/envios/${t.envioId}`" class="enlace">{{
                t.numeroEnvio
              }}</RouterLink>
              ({{ t.estadoEnvio.toLowerCase() }}), agregado el {{ fechaHora(t.fechaCreacion) }}
            </span>
            <span v-if="t.motivoRechazo" class="rechazo">
              <CircleAlert :size="13" /> {{ t.motivoRechazo }}
            </span>
          </div>
          <div class="item-acciones">
            <button
              v-if="t.motivoRechazo"
              type="button"
              class="btn btn-ghost"
              :disabled="!estado.activa || validando !== null"
              @click="corregir(t)"
            >
              Corregir ticket
            </button>
            <button
              type="button"
              class="btn btn-secondary"
              :disabled="!estado.activa || validando !== null"
              @click="validarUno(t)"
            >
              {{ validando === t.envioEquipoId ? "Validando…" : "Validar ahora" }}
            </button>
          </div>
        </li>
      </ul>
      <Pagination
        v-if="pagina.totalItems > pageSize"
        :page="page"
        :total="pagina.totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </div>
  </template>
</template>

<style scoped>
.item-acciones {
  display: flex;
  gap: 6px;
  flex: none;
}
.cabecera-acciones {
  display: flex;
  align-items: center;
  gap: 6px;
}
/* Teléfono: el ticket y el equipo en una línea y los botones debajo, a lo ancho. */
@media (max-width: 640px) {
  .cfg-item {
    flex-wrap: wrap;
  }
  .item-acciones {
    flex: 1 1 100%;
    flex-wrap: wrap;
    justify-content: flex-end;
  }
}
.aviso-encender {
  padding: 10px 18px;
  background: #fff4dc;
  color: #93600d;
  font-size: 13px;
  border-bottom: 1px solid #f0d49a;
}
.ticket {
  flex: none;
  min-width: 76px;
  padding: 6px 10px;
  border-radius: 8px;
  background: #f3f6f8;
  color: var(--primary);
  font-weight: 700;
  font-size: 14px;
  text-align: center;
}
.enlace {
  color: var(--primary);
  font-weight: 600;
}
.enlace:hover {
  text-decoration: underline;
}
.rechazo {
  display: flex;
  align-items: center;
  gap: 5px;
  margin-top: 5px;
  color: #b42318;
  font-size: 13px;
}
</style>
