<script setup>
/**
 * El chofer escaneó el QR de una salida: Transportación le entregó varios envíos juntos.
 *
 * Se recorre un envío a la vez, todo en esta pantalla: arriba el envío y hacia dónde va, debajo
 * sus equipos para tocarlos uno por uno, y al confirmar pasa solo al siguiente. Es a propósito
 * que no haya "marcar todos": cada toque es el chofer diciendo que tiene ese equipo delante.
 * Cada envío se confirma o rechaza por separado (la salida solo comparte el QR).
 */
import { computed, nextTick, onMounted, reactive, ref, watch } from "vue";
import { useRoute } from "vue-router";
import {
  ArrowRight,
  Check,
  CheckCircle2,
  MapPin,
  Package,
  PartyPopper,
  XCircle,
} from "lucide-vue-next";
import { choferService } from "@/services/choferService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { useUiStore } from "@/stores/uiStore";

const route = useRoute();
const ui = useUiStore();
const token = computed(() => route.params.token);

const cargando = ref(true);
const error = ref("");
const salida = ref(null);
const enviando = ref(false);
// Envío que se está verificando (por su token). Null: el resumen final.
const actualToken = ref(null);
// Equipos tocados, por envío: si el chofer salta a otro envío y vuelve, no pierde sus marcas.
const marcas = reactive({});
const rechazando = ref(false);
const motivo = ref("");
// Aviso breve tras confirmar o rechazar, antes de pasar al siguiente.
const recien = ref(null);
const tarjeta = ref(null);

const entregas = computed(() => salida.value?.entregas ?? []);
const pendientes = computed(() => entregas.value.filter((x) => x.resultado === "Pendiente"));
const revisadas = computed(() => entregas.value.length - pendientes.value.length);
const actual = computed(() => entregas.value.find((x) => x.tokenQr === actualToken.value) ?? null);
const posicion = computed(
  () => entregas.value.findIndex((x) => x.tokenQr === actualToken.value) + 1,
);

const sinMarcas = new Set();
const marcados = computed(() => (actual.value && marcas[actual.value.tokenQr]) || sinMarcas);
const totalEquipos = computed(() => actual.value?.equipos.length ?? 0);
const todosMarcados = computed(
  () => totalEquipos.value > 0 && marcados.value.size === totalEquipos.value,
);
const faltantes = computed(
  () => actual.value?.equipos.filter((x) => !marcados.value.has(x.envioEquipoId)) ?? [],
);

const estado = {
  Confirmada: { texto: "Confirmado", icono: CheckCircle2, clase: "ok" },
  Finalizada: { texto: "Entregado", icono: CheckCircle2, clase: "ok" },
  Rechazada: { texto: "No recibido", icono: XCircle, clase: "mal" },
  Vencida: { texto: "QR vencido", icono: XCircle, clase: "mal" },
  Reemplazada: { texto: "Reasignado", icono: XCircle, clase: "mal" },
};

function siguientePendiente(despuesDe = null) {
  const lista = entregas.value;
  const desde = despuesDe ? lista.findIndex((x) => x.tokenQr === despuesDe) + 1 : 0;
  // Primero los que siguen en orden; si no queda ninguno después, vuelve al principio.
  return (
    lista.slice(desde).find((x) => x.resultado === "Pendiente") ??
    lista.slice(0, desde).find((x) => x.resultado === "Pendiente") ??
    null
  );
}

async function cargar({ conservarActual = false } = {}) {
  error.value = "";
  try {
    // Solo la primera apertura con el QR cuenta como escaneo; recargar tras confirmar, no.
    const desde = salida.value ? "lista" : route.query.desde;
    const { data } = await choferService.abrirSalida(token.value, desde);
    salida.value = data;
    // Un juego de marcas por envío pendiente. Se conservan las de equipos que siguen en la
    // lista (si falló el envío, no hay que volver a tocarlos todos).
    for (const entrega of data.entregas) {
      const vigentes = new Set(entrega.equipos.map((x) => x.envioEquipoId));
      if (!marcas[entrega.tokenQr]) marcas[entrega.tokenQr] = new Set();
      for (const id of [...marcas[entrega.tokenQr]])
        if (!vigentes.has(id)) marcas[entrega.tokenQr].delete(id);
    }
    const sigueVigente = entregas.value.some(
      (x) => x.tokenQr === actualToken.value && x.resultado === "Pendiente",
    );
    if (!conservarActual || !sigueVigente)
      actualToken.value = siguientePendiente()?.tokenQr ?? null;
  } catch (e) {
    error.value = e.userMessage || "No fue posible abrir la salida.";
  } finally {
    cargando.value = false;
  }
}

function alternar(id) {
  const set = marcados.value;
  if (set.has(id)) set.delete(id);
  else set.add(id);
}

function irA(entrega) {
  if (entrega.resultado !== "Pendiente" || enviando.value) return;
  rechazando.value = false;
  motivo.value = "";
  actualToken.value = entrega.tokenQr;
}

/** Muestra el aviso un momento y pasa al siguiente envío pendiente (o al resumen). */
async function avanzar(hecho, ok) {
  const anterior = hecho.tokenQr;
  recien.value = { numero: hecho.numeroEnvio, destino: hecho.destino, ok };
  await cargar();
  actualToken.value = siguientePendiente(anterior)?.tokenQr ?? null;
  rechazando.value = false;
  motivo.value = "";
  const reducir = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
  setTimeout(() => (recien.value = null), reducir ? 1200 : 2200);
  await nextTick();
  tarjeta.value?.scrollIntoView({ behavior: reducir ? "auto" : "smooth", block: "start" });
}

async function confirmar() {
  const entrega = actual.value;
  if (!entrega || !todosMarcados.value) return;
  const ok = await confirmAction({
    title: "¿Tienes estos equipos?",
    html: `<p>Recibes <strong>${entrega.equipos.length}</strong> equipo(s) del envío <strong>${escapeHtml(entrega.numeroEnvio)}</strong>, que va para <strong>${escapeHtml(entrega.destino)}</strong>.</p><p>Desde este momento <strong>respondes tú</strong> por ellos.</p>`,
    confirmText: "Sí, los tengo",
  });
  if (!ok) return;
  enviando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    await choferService.confirmar(entrega.tokenQr, {
      envioEquipoIds: [...marcados.value],
      envioEquipoIdsFaltantes: [],
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    await avanzar(entrega, true);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible confirmar el envío.", "error");
    await cargar({ conservarActual: true });
  } finally {
    enviando.value = false;
  }
}

async function rechazar() {
  const entrega = actual.value;
  if (!entrega || !motivo.value.trim()) return;
  enviando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    await choferService.rechazar(entrega.tokenQr, {
      motivo: motivo.value.trim(),
      envioEquipoIdsFaltantes: faltantes.value.map((x) => x.envioEquipoId),
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    await avanzar(entrega, false);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible rechazar el envío.", "error");
    await cargar({ conservarActual: true });
  } finally {
    enviando.value = false;
  }
}

onMounted(cargar);
watch(token, () => {
  cargando.value = true;
  salida.value = null;
  actualToken.value = null;
  cargar();
});
</script>

<template>
  <section class="salida">
    <div v-if="cargando" class="chofer-vacio">Abriendo la salida…</div>

    <template v-else-if="error">
      <p class="chofer-aviso">{{ error }}</p>
      <button type="button" class="chofer-boton" @click="cargar()">Reintentar</button>
      <router-link to="/chofer" class="chofer-boton secundario" style="margin-top: 10px"
        >Volver a mis envíos</router-link
      >
    </template>

    <template v-else-if="salida">
      <!-- Avance: un punto por envío; se puede tocar uno pendiente para ir a él. -->
      <div class="salida-avance">
        <div class="salida-avance-texto">
          <strong
            >{{ revisadas }} de {{ entregas.length }}
            {{ entregas.length === 1 ? "envío revisado" : "envíos revisados" }}</strong
          >
          <span v-if="pendientes.length">{{ pendientes.length }} por verificar</span>
        </div>
        <ol class="salida-pasos" aria-label="Envíos de la salida">
          <li v-for="(entrega, i) in entregas" :key="entrega.tokenQr">
            <button
              type="button"
              class="salida-paso"
              :class="[
                estado[entrega.resultado]?.clase,
                { actual: entrega.tokenQr === actualToken },
              ]"
              :disabled="entrega.resultado !== 'Pendiente'"
              :aria-label="`Envío ${i + 1}: ${entrega.numeroEnvio}, para ${entrega.destino}`"
              :aria-current="entrega.tokenQr === actualToken ? 'step' : undefined"
              @click="irA(entrega)"
            >
              <Check v-if="estado[entrega.resultado]?.clase === 'ok'" :size="14" />
              <XCircle v-else-if="estado[entrega.resultado]?.clase === 'mal'" :size="14" />
              <template v-else>{{ i + 1 }}</template>
            </button>
          </li>
        </ol>
      </div>

      <!-- Lo que acaba de pasar, un momento, para que el cambio de envío no sorprenda. -->
      <Transition name="salida-aviso">
        <p v-if="recien" class="salida-recien" :class="recien.ok ? 'ok' : 'mal'" role="status">
          <component :is="recien.ok ? CheckCircle2 : XCircle" :size="20" />
          <span
            >{{ recien.numero }} ({{ recien.destino }})
            {{ recien.ok ? "confirmado" : "marcado como no recibido" }}.
            <template v-if="actual">Sigue con el próximo.</template></span
          >
        </p>
      </Transition>

      <!-- Envío actual -->
      <Transition name="salida-tarjeta" mode="out-in">
        <div v-if="actual" :key="actual.tokenQr" ref="tarjeta" class="salida-envio">
          <header class="salida-envio-cabecera">
            <span class="salida-envio-paso">Envío {{ posicion }} de {{ entregas.length }}</span>
            <h2>{{ actual.numeroEnvio }}</h2>
            <p class="salida-destino">
              <MapPin :size="22" />
              <span
                >Va para <strong>{{ actual.destino }}</strong></span
              >
            </p>
            <small>Sale de {{ actual.origen }}</small>
          </header>

          <template v-if="!rechazando">
            <div class="salida-equipos-titulo">
              <span>Toca cada equipo que tienes contigo</span>
              <strong :class="{ completo: todosMarcados }"
                >{{ marcados.size }}/{{ totalEquipos }}</strong
              >
            </div>
            <ul class="salida-equipos">
              <li v-for="equipo in actual.equipos" :key="equipo.envioEquipoId">
                <button
                  type="button"
                  class="salida-equipo"
                  :class="{ marcado: marcados.has(equipo.envioEquipoId) }"
                  :aria-pressed="marcados.has(equipo.envioEquipoId)"
                  @click="alternar(equipo.envioEquipoId)"
                >
                  <span class="salida-equipo-marca" aria-hidden="true">
                    <Check v-if="marcados.has(equipo.envioEquipoId)" :size="20" />
                    <Package v-else :size="20" />
                  </span>
                  <span class="salida-equipo-texto">
                    <strong>{{ equipo.tipoEquipo }}</strong>
                    <span>{{ equipo.marca }} {{ equipo.modelo }}</span>
                    <small
                      >Activo {{ equipo.codigoActivo || "—" }} · Serie
                      {{ equipo.numeroSerie || "—" }}</small
                    >
                  </span>
                </button>
              </li>
            </ul>

            <div class="salida-acciones">
              <button
                type="button"
                class="chofer-boton accion"
                :disabled="!todosMarcados || enviando"
                @click="confirmar"
              >
                <CheckCircle2 :size="20" />
                {{
                  enviando
                    ? "Confirmando…"
                    : todosMarcados
                      ? `Confirmo que tengo los ${totalEquipos}`
                      : `Faltan ${totalEquipos - marcados.size} por marcar`
                }}
              </button>
              <button
                type="button"
                class="salida-enlace peligro"
                :disabled="enviando"
                @click="rechazando = true"
              >
                Falta algo o no lo recibo
              </button>
            </div>
          </template>

          <template v-else>
            <div class="salida-rechazo">
              <h3>No recibo el envío {{ actual.numeroEnvio }}</h3>
              <p v-if="faltantes.length">
                Equipos que <strong>no</strong> marcaste:
                {{
                  faltantes.map((x) => x.codigoActivo || x.numeroSerie || x.tipoEquipo).join(", ")
                }}
              </p>
              <p>Este envío vuelve a Transportación. Los demás de la salida siguen igual.</p>
              <label for="motivo">¿Qué pasó?</label>
              <textarea
                id="motivo"
                v-model="motivo"
                rows="3"
                maxlength="2000"
                class="salida-motivo"
              />
            </div>
            <div class="salida-acciones">
              <button
                type="button"
                class="chofer-boton peligro"
                :disabled="enviando || !motivo.trim()"
                @click="rechazar"
              >
                <XCircle :size="20" /> {{ enviando ? "Enviando…" : "No lo recibo" }}
              </button>
              <button
                type="button"
                class="salida-enlace"
                :disabled="enviando"
                @click="rechazando = false"
              >
                Volver a los equipos
              </button>
            </div>
          </template>
        </div>

        <!-- Resumen: ya no queda nada por verificar. -->
        <div v-else key="resumen" class="salida-envio salida-resumen">
          <PartyPopper :size="34" class="salida-resumen-icono" />
          <h2>Revisaste toda la salida</h2>
          <ul>
            <li v-for="entrega in entregas" :key="entrega.tokenQr">
              <span>
                <strong>{{ entrega.numeroEnvio }}</strong>
                <small><MapPin :size="13" /> {{ entrega.destino }}</small>
              </span>
              <span class="salida-estado" :class="estado[entrega.resultado]?.clase">
                <component :is="estado[entrega.resultado]?.icono ?? CheckCircle2" :size="16" />
                {{ estado[entrega.resultado]?.texto ?? entrega.resultado }}
              </span>
            </li>
          </ul>
          <router-link to="/chofer" class="chofer-boton">
            Ir a mis envíos <ArrowRight :size="18" />
          </router-link>
        </div>
      </Transition>
    </template>
  </section>
</template>

<style scoped>
/* Avance */
.salida-avance {
  margin-bottom: 12px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: #fff;
}
.salida-avance-texto {
  display: flex;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 10px;
}
.salida-avance-texto span {
  color: var(--muted);
}
.salida-pasos {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.salida-paso {
  width: 34px;
  height: 34px;
  display: grid;
  place-items: center;
  border: 2px solid #cfd6e1;
  border-radius: 50%;
  background: #fff;
  color: #5f6c80;
  font-weight: 700;
  font-size: 13px;
  transition:
    background-color 0.2s ease,
    border-color 0.2s ease,
    transform 0.2s ease;
}
.salida-paso.actual {
  border-color: var(--primary);
  background: var(--primary);
  color: #fff;
  transform: scale(1.08);
}
.salida-paso.ok {
  border-color: #227955;
  background: #e5f5ec;
  color: #227955;
}
.salida-paso.mal {
  border-color: #b42318;
  background: #fdecec;
  color: #b42318;
}
.salida-paso:disabled {
  cursor: default;
}

/* Aviso breve */
.salida-recien {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 0 12px;
  padding: 12px 14px;
  border-radius: 10px;
  font-weight: 600;
}
.salida-recien.ok {
  background: #e5f5ec;
  color: #227955;
}
.salida-recien.mal {
  background: #fdecec;
  color: #b42318;
}
.salida-aviso-enter-active,
.salida-aviso-leave-active {
  transition:
    opacity 0.25s ease,
    transform 0.25s ease;
}
.salida-aviso-enter-from,
.salida-aviso-leave-to {
  opacity: 0;
  transform: translateY(-6px);
}

/* Tarjeta del envío */
.salida-envio {
  scroll-margin-top: 70px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: #fff;
  box-shadow: var(--shadow);
}
.salida-envio-cabecera {
  padding: 16px;
  border-radius: 12px 12px 0 0;
  background: #e6eef2;
  border-bottom: 1px solid var(--border);
}
.salida-envio-paso {
  color: var(--muted);
  font-size: 13px;
  font-weight: 600;
}
.salida-envio-cabecera h2 {
  margin: 2px 0 8px;
  font-size: 20px;
  color: #22323c;
  font-variant-numeric: tabular-nums;
}
.salida-destino {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 0 4px;
  font-size: 18px;
  color: #22323c;
}
.salida-destino svg {
  flex: none;
  color: var(--primary);
}
.salida-envio-cabecera small {
  color: var(--muted);
}
.salida-tarjeta-enter-active,
.salida-tarjeta-leave-active {
  transition:
    opacity 0.25s ease,
    transform 0.25s ease;
}
.salida-tarjeta-enter-from {
  opacity: 0;
  transform: translateX(24px);
}
.salida-tarjeta-leave-to {
  opacity: 0;
  transform: translateX(-24px);
}

/* Equipos */
.salida-equipos-titulo {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding: 14px 16px 8px;
  color: #4c5970;
}
.salida-equipos-titulo strong {
  min-width: 48px;
  padding: 3px 10px;
  border-radius: 12px;
  background: #edf0f4;
  color: #4c5970;
  text-align: center;
  font-variant-numeric: tabular-nums;
}
.salida-equipos-titulo strong.completo {
  background: #e5f5ec;
  color: #227955;
}
.salida-equipos {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin: 0;
  padding: 0 16px;
  list-style: none;
}
.salida-equipo {
  width: 100%;
  min-height: 64px;
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 12px;
  border: 2px solid var(--border);
  border-radius: 10px;
  background: #fff;
  color: inherit;
  text-align: left;
  transition:
    border-color 0.15s ease,
    background-color 0.15s ease;
}
.salida-equipo.marcado {
  border-color: #227955;
  background: #f0f8f4;
}
.salida-equipo-marca {
  flex: none;
  width: 40px;
  height: 40px;
  display: grid;
  place-items: center;
  border-radius: 50%;
  background: #edf0f4;
  color: #5f6c80;
  transition:
    background-color 0.15s ease,
    color 0.15s ease,
    transform 0.15s ease;
}
.salida-equipo.marcado .salida-equipo-marca {
  background: #227955;
  color: #fff;
  transform: scale(1.06);
}
.salida-equipo-texto {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 1px;
}
.salida-equipo-texto strong {
  color: #22323c;
}
.salida-equipo-texto span {
  color: #4c5970;
}
.salida-equipo-texto small {
  color: var(--muted);
  font-size: 13px;
  overflow-wrap: anywhere;
}

/* Acciones: el botón principal queda al alcance del pulgar mientras se recorren los equipos. */
.salida-acciones {
  position: sticky;
  bottom: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin-top: 14px;
  padding: 12px 16px 16px;
  border-top: 1px solid var(--border);
  border-radius: 0 0 12px 12px;
  background: #fff;
}
.salida-enlace {
  min-height: 44px;
  border: 0;
  background: transparent;
  color: var(--primary);
  font-weight: 600;
  font-size: 15px;
}
.salida-enlace.peligro {
  color: #b42318;
}

/* Rechazo */
.salida-rechazo {
  padding: 14px 16px 0;
}
.salida-rechazo h3 {
  margin: 0 0 8px;
  font-size: 16px;
}
.salida-rechazo p {
  margin: 0 0 8px;
  color: #4c5970;
}
.salida-motivo {
  width: 100%;
  margin-top: 6px;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  font-size: 15px;
}

/* Resumen */
.salida-resumen {
  padding: 20px 16px 16px;
  text-align: center;
}
.salida-resumen-icono {
  color: var(--primary);
}
.salida-resumen h2 {
  margin: 6px 0 14px;
  font-size: 18px;
}
.salida-resumen ul {
  margin: 0 0 16px;
  padding: 0;
  list-style: none;
  text-align: left;
}
.salida-resumen li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 10px 0;
  border-top: 1px solid var(--border);
}
.salida-resumen li > span:first-child {
  display: flex;
  flex-direction: column;
  min-width: 0;
  overflow-wrap: anywhere;
}
/* Destino largo o equipo sin espacios: se parte en vez de desbordar la tarjeta. */
.salida-envio-cabecera,
.salida-equipo-texto,
.salida-rechazo p {
  overflow-wrap: anywhere;
}
.salida-resumen small {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  color: var(--muted);
}
.salida-estado {
  flex: none;
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-weight: 600;
}
.salida-estado.ok {
  color: #227955;
}
.salida-estado.mal {
  color: #b42318;
}

@media (prefers-reduced-motion: reduce) {
  .salida-tarjeta-enter-from,
  .salida-tarjeta-leave-to {
    transform: none;
  }
}
</style>
