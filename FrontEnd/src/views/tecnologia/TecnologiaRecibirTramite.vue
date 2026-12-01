<script setup>
/**
 * "Recibir de Trámite": soporte técnico confirma, equipo por equipo, lo que Trámite y Archivo dice
 * haber dejado en Tecnología. Recién al confirmar el envío queda en Tecnología (recibido, o con
 * incidencia si algo vino mal) y Trámite deja de responder por él.
 *
 * Se abre sobre todo en el teléfono de soporte, con la cámara apuntando al QR de Trámite, y
 * también en la PC. Se llega de tres formas, y cada una es una vía distinta para el backend:
 *  - ?token=…     el QR del teléfono de Trámite (vía Qr), leído con «Escanear QR» (EscanerQr) o
 *                 con la cámara del teléfono, porque el QR es un enlace a esta pantalla.
 *  - ?codigo=…    el código corto, si la cámara no lee el QR (vía Codigo). Sin nada en la URL se
 *                 pide ese código.
 *  - ?envios=1,2  desde la bandeja, sin el código de Trámite (vía SinQr): pide motivo, que queda
 *                 en el historial.
 *
 * Lo normal es que todo llegue bien, así que cada equipo empieza en "Recibido" y solo se tocan las
 * excepciones; el que ya traía un daño o le faltaba algo de un tramo anterior empieza con ese
 * problema escrito; si soporte lo deja tal cual, no se reporta de nuevo a Trámite (sinCambios).
 * Los equipos ya reportados faltantes no se piden: entran con incidencia.
 *
 * Si Trámite marcó un envío que no trajo, "No llegó, dejar pendiente" lo saca de esta recepción:
 * sigue por confirmar, a cargo de Trámite. Tiene que quedar al menos un envío incluido.
 */
import { computed, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { AlertTriangle, ArrowLeft, CheckCircle2, QrCode, RefreshCw, Search } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import EscanerQr from "@/components/chofer/EscanerQr.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EquipoVerificacionFila from "@/components/tramite/EquipoVerificacionFila.vue";
import {
  recepcionTramiteService,
  VIAS_RECEPCION_TRAMITE,
} from "@/services/recepcionTramiteService";
import { RESULTADOS_EQUIPO } from "@/services/tramiteService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { fechaHora, haceCuanto } from "@/utils/fechas";
import { useUiStore } from "@/stores/uiStore";
import "@/assets/styles/verificacion-columnas.css";

const BANDEJA = "/tecnologia/revision";
const MOTIVO_MINIMO = 3;
const MOTIVO_MAXIMO = 500;
const COMENTARIO_MAXIMO = 500;
const CODIGO_MAXIMO = 8;

const route = useRoute();
const router = useRouter();
const ui = useUiStore();

const token = computed(() => String(route.query.token ?? "").trim());
const codigo = computed(() =>
  String(route.query.codigo ?? "")
    .trim()
    .toUpperCase(),
);
const pedidos = computed(() =>
  String(route.query.envios ?? "")
    .split(",")
    .map((x) => Number.parseInt(x, 10))
    .filter((x) => Number.isInteger(x) && x > 0),
);
const via = computed(() => {
  if (token.value) return VIAS_RECEPCION_TRAMITE.qr;
  if (codigo.value) return VIAS_RECEPCION_TRAMITE.codigo;
  return VIAS_RECEPCION_TRAMITE.sinQr;
});
const sinCodigo = computed(() => via.value === VIAS_RECEPCION_TRAMITE.sinQr);
// Abierta sin QR, sin código y sin envíos (el botón "Recibir de Trámite" de la bandeja): se pide
// el código que muestra el teléfono de Trámite.
const pideCodigo = computed(() => !token.value && !codigo.value && !pedidos.value.length);

const cargando = ref(false);
const enviando = ref(false);
const error = ref("");
const fallaCarga = ref(false);
const vencido = ref(false);
// Los envíos del lote vencido, para pasar a recibirlos sin código (con motivo).
const idsVencidos = ref([]);
const envios = ref([]);
const motivo = ref("");
const motivoTocado = ref(false);
const codigoEscrito = ref("");
// La cámara abierta para leer el QR de Trámite (EscanerQr).
const escaneando = ref(false);
// Lo verificado, por equipo: { resultado, comentario }. Vive fuera de la lista para que una
// recarga (409, 400) no borre lo que ya se marcó.
const verificacion = reactive({});
// Los envíos que soporte deja fuera porque no llegaron, por envioId. También sobreviven a una
// recarga; se limpian al abrir otra entrega.
const dejados = reactive({});

const estado = (equipo) => verificacion[equipo.envioEquipoId];
// Dejar uno pendiente solo tiene sentido en una entrega que Trámite declaró (QR o código) y con
// más de un envío: con uno solo, lo que corresponde es no confirmar. Sin código, soporte ya eligió
// en la bandeja qué recibe.
const puedeDejar = computed(() => !sinCodigo.value && envios.value.length > 1);
const dejado = (envio) => puedeDejar.value && Boolean(dejados[envio.envioId]);
const incluidos = computed(() => envios.value.filter((x) => !dejado(x)));
const pendientesDejados = computed(() => envios.value.filter((x) => dejado(x)));
const equipos = computed(() => incluidos.value.flatMap((x) => x.equipos ?? []));
const faltantesPrevios = computed(() =>
  incluidos.value.reduce((total, x) => total + (x.equiposFaltantes ?? 0), 0),
);
const comentarioValido = (v) => v.resultado === "Recibido" || v.comentario.trim().length >= 3;
const excepciones = computed(() =>
  incluidos.value.flatMap((envio) =>
    (envio.equipos ?? [])
      .filter((equipo) => estado(equipo).resultado !== "Recibido")
      .map((equipo) => ({ envio, equipo, ...estado(equipo) })),
  ),
);
const motivoLimpio = computed(() => motivo.value.trim());
const motivoValido = computed(
  () =>
    !sinCodigo.value ||
    (motivoLimpio.value.length >= MOTIVO_MINIMO && motivoLimpio.value.length <= MOTIVO_MAXIMO),
);
const listo = computed(
  () =>
    incluidos.value.length > 0 &&
    equipos.value.every((x) => comentarioValido(estado(x))) &&
    motivoValido.value,
);

// Cabecera: quién lo trae, cuándo lo dejó y cuántos envíos son.
const entregadores = computed(() => [
  ...new Set(envios.value.map((x) => x.entregadoPor).filter(Boolean)),
]);
const entregadoEn = computed(() => {
  const fechas = envios.value
    .map((x) => x.entregadoEn)
    .filter(Boolean)
    .sort((a, b) => new Date(a) - new Date(b));
  return fechas[0] ?? null;
});
const textoVia = computed(() => {
  if (via.value === VIAS_RECEPCION_TRAMITE.qr) return "QR de Trámite";
  if (via.value === VIAS_RECEPCION_TRAMITE.codigo) return `Código ${codigo.value}`;
  return "Sin código, con motivo";
});
const textoBoton = computed(() =>
  incluidos.value.length === 1
    ? "Confirmar recepción (1 envío)"
    : `Confirmar recepción (${incluidos.value.length} envíos)`,
);
const textoResultado = (valor) => RESULTADOS_EQUIPO.find((x) => x.valor === valor)?.texto ?? valor;
const textoFaltantes = (n) =>
  n === 1
    ? "1 equipo ya reportado como faltante: entra con incidencia."
    : `${n} equipos ya reportados como faltantes: entran con incidencia.`;

// El tipo de la incidencia previa (TiposIncidencia) decide cómo empieza el equipo.
const RESULTADO_POR_TIPO = { DANO: "Danado", INCOMPLETO: "Incompleto" };

/**
 * Cómo empieza un equipo. El que ya traía un problema de un tramo anterior empieza marcado con
 * ese texto: soporte solo confirma que sigue igual. Dañado o Incompleto lo dice el tipo de la
 * incidencia (problemaConocidoTipo), nunca el texto: una incidencia registrada a mano puede decir
 * "Le falta el cargador" y ser INCOMPLETO. Sin tipo conocido empieza en Recibido.
 */
function estadoInicial(equipo) {
  const resultado = RESULTADO_POR_TIPO[equipo.problemaConocidoTipo];
  if (!resultado) return { resultado: "Recibido", comentario: "" };
  const comentario = String(equipo.problemaConocido ?? "")
    .trim()
    .slice(0, COMENTARIO_MAXIMO);
  // Se guarda cómo empezó para saber, al confirmar, si soporte lo dejó tal cual.
  return { resultado, comentario, conocido: { resultado, comentario } };
}

/**
 * El equipo sigue con el problema que ya traía, sin tocar ni el resultado ni el texto: no es un
 * problema nuevo y el servidor no lo atribuye a Trámite (lo comprueba él). Si soporte cambia
 * cualquiera de los dos, es un problema nuevo, como cualquier otro.
 */
const sinCambios = (v) =>
  Boolean(v.conocido) &&
  v.resultado === v.conocido.resultado &&
  v.comentario.trim() === v.conocido.comentario;

// La URL la cambia la pantalla al quitar lo que ya no está pendiente; eso no pide recargar.
let urlPropia = false;

/** Deja en la URL solo los envíos que siguen pendientes. */
function ajustarUrl(ids) {
  // Si no queda ninguno la URL no se toca: así el aviso dice que ya no esperan, no que no se eligió nada.
  if (!ids.length || ids.length === pedidos.value.length) return;
  urlPropia = true;
  router.replace({ query: { envios: ids.join(",") } });
}

/** Un lote del QR o del código. Si venció no se recibe por esa vía: se ofrece hacerlo con motivo. */
function delLote(data) {
  vencido.value = Boolean(data.vencido);
  if (vencido.value) {
    idsVencidos.value = (data.envios ?? []).map((x) => x.envioId);
    return [];
  }
  return data.envios ?? [];
}

async function traer() {
  if (token.value) return delLote((await recepcionTramiteService.loteToken(token.value)).data);
  if (codigo.value) return delLote((await recepcionTramiteService.loteCodigo(codigo.value)).data);
  if (!pedidos.value.length) return [];
  const { data } = await recepcionTramiteService.pendientes();
  // Sin código se recibe tanto lo que Trámite declaró como lo que trajo sin marcar.
  const quedan = [
    ...(data.porConfirmar ?? []).flatMap((lote) => lote.envios ?? []),
    ...(data.sinDeclarar ?? []),
  ].filter((x) => pedidos.value.includes(x.envioId));
  ajustarUrl(quedan.map((x) => x.envioId));
  return quedan;
}

/**
 * conservarError: la recarga tras un envío fallido no tapa el mensaje del servidor ("ya lo confirmó
 * {nombre}"). Si además falla (p. ej. 404: otro de soporte confirmó y el QR ya no existe), se sigue
 * viendo ese mensaje con el camino de vuelta a la bandeja.
 */
async function cargar({ conservarError = false } = {}) {
  fallaCarga.value = false;
  vencido.value = false;
  idsVencidos.value = [];
  if (pideCodigo.value) {
    envios.value = [];
    return;
  }
  cargando.value = !envios.value.length;
  try {
    const quedan = await traer();
    for (const equipo of quedan.flatMap((x) => x.equipos ?? []))
      verificacion[equipo.envioEquipoId] ??= estadoInicial(equipo);
    envios.value = quedan;
  } catch (e) {
    envios.value = [];
    if (!conservarError || !error.value)
      error.value = e.userMessage || "No fue posible cargar la entrega de Trámite y Archivo.";
    // Un 404 o 409 es una respuesta (el código no existe, ya se confirmó): no se ofrece
    // reintentar. Sin respuesta, sí.
    fallaCarga.value = !e.response;
  } finally {
    cargando.value = false;
  }
}

function buscarCodigo() {
  const valor = codigoEscrito.value.trim().toUpperCase();
  if (!valor) return;
  router.push({ query: { codigo: valor } });
}

function recibirSinCodigo() {
  router.push({ query: { envios: idsVencidos.value.join(",") } });
}

function resumenHtml() {
  const partes = [
    `<p>Recibes ${incluidos.value.length} envío(s) con ${equipos.value.length} equipo(s) por verificar` +
      (entregadores.value.length
        ? ` de <strong>${escapeHtml(entregadores.value.join(", "))}</strong>`
        : "") +
      ".</p>",
  ];
  if (excepciones.value.length) {
    const items = excepciones.value
      .map(
        (x) =>
          `<li><strong>${escapeHtml(textoResultado(x.resultado))}</strong> · ${escapeHtml(x.envio.numeroEnvio)} · ${escapeHtml(x.equipo.tipoEquipo)} (${escapeHtml(x.equipo.serial || x.equipo.etiqueta || "sin serial")}): ${escapeHtml(x.comentario.trim())}` +
          (sinCambios(x) ? " <em>(ya venía así: no se reporta de nuevo)</em>" : "") +
          "</li>",
      )
      .join("");
    partes.push(
      `<p>${excepciones.value.length} equipo(s) quedarán con problema:</p>` +
        `<ul style="text-align:left;margin:0 0 12px;padding-left:20px">${items}</ul>`,
    );
  } else if (equipos.value.length) {
    partes.push("<p>Todos los equipos llegaron bien.</p>");
  }
  if (faltantesPrevios.value)
    partes.push(`<p>${escapeHtml(textoFaltantes(faltantesPrevios.value))}</p>`);
  if (pendientesDejados.value.length)
    partes.push(
      `<p><strong>${escapeHtml(pendientesDejados.value.map((x) => x.numeroEnvio).join(", "))}</strong>: ` +
        (pendientesDejados.value.length === 1
          ? "no llegó; queda pendiente, a cargo de Trámite y Archivo.</p>"
          : "no llegaron; quedan pendientes, a cargo de Trámite y Archivo.</p>"),
    );
  partes.push(
    sinCodigo.value
      ? `<p>Lo recibes sin el código de Trámite y Archivo. Motivo: ${escapeHtml(motivoLimpio.value)}</p>`
      : via.value === VIAS_RECEPCION_TRAMITE.qr
        ? "<p>Lo recibes con el QR de Trámite y Archivo.</p>"
        : `<p>Lo recibes con el código <strong>${escapeHtml(codigo.value)}</strong> de Trámite y Archivo.</p>`,
  );
  partes.push("<p>Desde este momento Tecnología responde por lo recibido.</p>");
  return partes.join("");
}

async function confirmar() {
  motivoTocado.value = true;
  if (!listo.value || enviando.value) return;
  const ok = await confirmAction({
    title: "Confirmar la recepción",
    html: resumenHtml(),
    confirmText: "Sí, lo recibí",
  });
  if (!ok) return;
  enviando.value = true;
  error.value = "";
  try {
    const ubicacion = await obtenerUbicacion();
    await recepcionTramiteService.recibir({
      // Un envío con todos sus equipos ya faltantes va con la lista vacía: se cierra con incidencia.
      envios: incluidos.value.map((envio) => ({
        envioId: envio.envioId,
        equipos: (envio.equipos ?? []).map((equipo) => {
          const v = estado(equipo);
          return {
            envioEquipoId: equipo.envioEquipoId,
            resultado: v.resultado,
            comentario: v.resultado === "Recibido" ? null : v.comentario.trim(),
          };
        }),
      })),
      via: via.value,
      token: via.value === VIAS_RECEPCION_TRAMITE.qr ? token.value : null,
      codigo: via.value === VIAS_RECEPCION_TRAMITE.codigo ? codigo.value : null,
      motivo: sinCodigo.value ? motivoLimpio.value : null,
      equiposConProblemaConocido: equipos.value
        .filter((equipo) => sinCambios(estado(equipo)))
        .map((equipo) => equipo.envioEquipoId),
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Recibido. El envío quedó en Tecnología.", "success");
    notifyNotificationsChanged();
    router.push(BANDEJA);
  } catch (e) {
    // El mensaje del servidor, tal cual ("ya lo confirmó {nombre}", el código venció…). Lo marcado
    // no se toca. Un 409 o un 400 es que algo cambió: se recarga para ver lo que queda.
    error.value = e.userMessage || "No fue posible registrar la recepción.";
    const status = e.response?.status;
    if (status === 409 || status === 400) await cargar({ conservarError: true });
  } finally {
    enviando.value = false;
  }
}

// La misma pantalla puede abrirse con otro QR, otro código u otros envíos sin desmontarse.
watch(
  () => route.fullPath,
  () => {
    // El ajuste de la URL que hace la propia pantalla no es otra entrega: ya está cargada.
    if (urlPropia) {
      urlPropia = false;
      return;
    }
    error.value = "";
    motivoTocado.value = false;
    codigoEscrito.value = codigo.value;
    for (const id of Object.keys(dejados)) delete dejados[id];
    cargar();
  },
  { immediate: true },
);
</script>

<template>
  <div class="recibir-tramite">
    <PageHeader
      title="Recibir de Trámite"
      subtitle="Revisa lo que Trámite y Archivo dejó en Tecnología y confirma que lo recibiste"
    >
      <router-link :to="BANDEJA" class="btn btn-ghost">
        <ArrowLeft :size="15" /> Volver a la bandeja
      </router-link>
    </PageHeader>

    <div v-if="cargando" class="page-loading">Cargando la entrega de Trámite y Archivo…</div>

    <!-- El QR o el código venció: Trámite lo muestra de nuevo, o se recibe sin código con motivo. -->
    <BaseCard v-else-if="vencido">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> El código venció. Pide a Trámite que lo
        muestre de nuevo.
      </p>
      <div class="acciones-vacio">
        <button
          v-if="idsVencidos.length"
          type="button"
          class="btn btn-secondary"
          @click="recibirSinCodigo"
        >
          Recibir sin código (con motivo)
        </button>
        <router-link :to="BANDEJA" class="btn btn-ghost">Ir a la bandeja</router-link>
      </div>
    </BaseCard>

    <!-- Sin QR (o con un código que no se encontró): se escribe el código que muestra Trámite. -->
    <BaseCard v-else-if="pideCodigo || (codigo && !envios.length)" title="Buscar la entrega">
      <p v-if="error" class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> {{ error }}
      </p>
      <p class="ayuda">
        Toca «Escanear QR» y apunta la cámara al QR que muestra el teléfono de Trámite y Archivo. Si
        la cámara no lo lee, escribe el código que aparece debajo del QR.
      </p>
      <button
        type="button"
        class="btn btn-primary boton-grande escanear"
        @click="escaneando = true"
      >
        <QrCode :size="20" /> Escanear QR
      </button>
      <form class="buscar-codigo" @submit.prevent="buscarCodigo">
        <label for="codigo-entrega" class="etiqueta">Código de la entrega</label>
        <div class="buscar-fila">
          <input
            id="codigo-entrega"
            v-model="codigoEscrito"
            class="campo-codigo"
            type="text"
            inputmode="text"
            autocomplete="off"
            autocapitalize="characters"
            spellcheck="false"
            :maxlength="CODIGO_MAXIMO"
            placeholder="Ej.: K7M2QX"
          />
          <button type="submit" class="btn btn-primary" :disabled="!codigoEscrito.trim()">
            <Search :size="15" /> Buscar
          </button>
        </div>
      </form>
    </BaseCard>

    <BaseCard v-else-if="!envios.length">
      <p class="aviso" role="alert">
        {{
          error ||
          (token || pedidos.length
            ? "Ninguno de estos envíos sigue esperando que lo recibas."
            : "No se eligió ningún envío para recibir.")
        }}
      </p>
      <div class="acciones-vacio">
        <button v-if="fallaCarga" type="button" class="btn btn-secondary" @click="cargar">
          <RefreshCw :size="15" /> Reintentar
        </button>
        <router-link :to="BANDEJA" class="btn btn-primary">Ir a la bandeja</router-link>
      </div>
    </BaseCard>

    <!-- En el teléfono una columna con el botón pegado abajo; desde 900 px los equipos a la
         izquierda y el resumen fijo a la derecha (verificacion-columnas.css). -->
    <div v-else class="verificacion-columnas">
      <div class="verificacion-lista">
        <BaseCard>
          <dl class="cabecera">
            <div>
              <dt>Lo trae</dt>
              <dd>{{ entregadores.join(", ") || "—" }}</dd>
            </div>
            <div>
              <dt>Entregó</dt>
              <dd v-if="entregadoEn">
                {{ fechaHora(entregadoEn) }} <small>({{ haceCuanto(entregadoEn) }})</small>
              </dd>
              <dd v-else>Sin marcar la entrega</dd>
            </div>
            <div>
              <dt>Envíos</dt>
              <dd>
                {{ envios.length }}
                <small v-if="pendientesDejados.length"
                  >({{ pendientesDejados.length }} no
                  {{ pendientesDejados.length === 1 ? "llegó" : "llegaron" }})</small
                >
              </dd>
            </div>
            <div>
              <dt>Cómo se recibe</dt>
              <dd>{{ textoVia }}</dd>
            </div>
          </dl>
          <p class="aviso info">
            Todo empieza como Recibido. Cambia solo lo que no llegó bien: Incompleto si le falta
            algo (la fuente, el cargador), Dañado si llegó roto, Falta si no está.
          </p>
        </BaseCard>

        <BaseCard v-if="sinCodigo" title="Recibir sin código">
          <label for="motivo-sin-codigo" class="etiqueta"
            >Recibes sin el código de Trámite y Archivo. Indica por qué; quedará en el
            historial.</label
          >
          <textarea
            id="motivo-sin-codigo"
            v-model="motivo"
            class="motivo"
            rows="2"
            :maxlength="MOTIVO_MAXIMO"
            placeholder="Ej.: a Trámite se le descargó el teléfono"
            :aria-invalid="motivoTocado && !motivoValido"
            aria-describedby="motivo-ayuda"
            @blur="motivoTocado = true"
          />
          <small id="motivo-ayuda" :class="{ falta: motivoTocado && !motivoValido }"
            >Obligatorio: de {{ MOTIVO_MINIMO }} a {{ MOTIVO_MAXIMO }} caracteres ·
            {{ motivo.length }}/{{ MOTIVO_MAXIMO }}</small
          >
        </BaseCard>

        <BaseCard
          v-for="envio in envios"
          :key="envio.envioId"
          :title="`${envio.numeroEnvio} · ${envio.filial}`"
          :class="{ 'envio-dejado': dejado(envio) }"
        >
          <template v-if="puedeDejar" #actions>
            <label class="dejar-pendiente">
              <input v-model="dejados[envio.envioId]" type="checkbox" />
              No llegó, dejar pendiente
            </label>
          </template>
          <p v-if="entregadores.length > 1" class="quien">
            Lo trae {{ envio.entregadoPor }}
            <template v-if="envio.entregadoEn">
              · entregó {{ fechaHora(envio.entregadoEn) }}</template
            >
            <template v-else> · sin marcar la entrega</template>
          </p>
          <p v-if="dejado(envio)" class="nota-dejado">
            No se recibe ahora: queda pendiente, a cargo de Trámite y Archivo, y se recibe cuando
            llegue.
          </p>
          <template v-else>
            <p v-if="envio.equiposFaltantes && envio.equipos?.length" class="nota-faltantes">
              {{ textoFaltantes(envio.equiposFaltantes) }}
            </p>
            <p v-if="!envio.equipos?.length" class="nota-faltantes">
              Todos sus equipos se reportaron faltantes. Confírmalo para cerrarlo con incidencia.
            </p>
            <EquipoVerificacionFila
              v-for="equipo in envio.equipos"
              :key="equipo.envioEquipoId"
              v-model:resultado="estado(equipo).resultado"
              v-model:comentario="estado(equipo).comentario"
              :equipo="equipo"
            />
          </template>
        </BaseCard>
      </div>

      <div class="verificacion-panel recibir-panel">
        <p class="contador" aria-live="polite">
          {{ equipos.length }} equipo(s) ·
          <span :class="{ conProblema: excepciones.length }">
            {{
              excepciones.length ? `${excepciones.length} con problema` : "todos recibidos"
            }}</span
          >
        </p>
        <p v-if="faltantesPrevios" class="contador-dejados">
          {{
            faltantesPrevios === 1
              ? "1 ya faltaba: entra con incidencia"
              : `${faltantesPrevios} ya faltaban: entran con incidencia`
          }}
        </p>
        <p v-if="pendientesDejados.length" class="contador-dejados">
          {{
            pendientesDejados.length === 1
              ? "1 envío queda pendiente"
              : `${pendientesDejados.length} envíos quedan pendientes`
          }}, a cargo de Trámite
        </p>
        <p v-if="!incluidos.length" class="aviso" role="alert">
          Incluye al menos un envío para confirmar. Si no llegó ninguno, no confirmes: siguen a
          cargo de Trámite y Archivo.
        </p>
        <p v-else-if="sinCodigo && motivoTocado && !motivoValido" class="aviso" role="alert">
          Escribe el motivo para recibir sin el código.
        </p>
        <p v-if="error" class="aviso" role="alert">{{ error }}</p>
        <button
          type="button"
          class="btn btn-primary boton-grande"
          :disabled="!listo || enviando"
          @click="confirmar"
        >
          <CheckCircle2 :size="18" /> {{ enviando ? "Guardando…" : textoBoton }}
        </button>
      </div>
    </div>

    <!-- Cámara del teléfono de soporte: un QR de Trámite abre esta misma pantalla con su token. -->
    <EscanerQr v-if="escaneando" destino="tecnologia" @cerrar="escaneando = false" />
  </div>
</template>

<style scoped>
/* La cabecera del layout general mide 68 px: el panel fijo queda justo debajo. */
.recibir-tramite {
  --verificacion-panel-tope: 84px;
}
.cabecera {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(140px, 1fr));
  gap: 10px 16px;
  margin: 0 0 12px;
}
.cabecera dt {
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.03em;
}
.cabecera dd {
  margin: 2px 0 0;
  font-size: 15px;
  font-weight: 600;
  overflow-wrap: anywhere;
}
.cabecera small {
  color: var(--muted);
  font-weight: 400;
}
/* Mismos tonos que Recibir del chofer y las pantallas del teléfono (pantalla-movil.css). */
.aviso {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  margin: 0 0 12px;
  padding: 12px 14px;
  border: 1px solid #f5c26b;
  border-radius: 10px;
  background: #fff4e5;
  color: #7a4b00;
}
.aviso svg {
  flex-shrink: 0;
  margin-top: 2px;
}
.aviso.info {
  margin: 0;
  border-color: #c7d9e5;
  background: #eef4f8;
  color: var(--ink);
}
.acciones-vacio {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}
.ayuda {
  margin: 0 0 12px;
  color: var(--muted);
}
.escanear {
  margin-bottom: 16px;
}
.buscar-fila {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 4px;
}
.campo-codigo {
  flex: 1 1 160px;
  min-width: 0;
  min-height: 44px;
  padding: 8px 12px;
  border: 1px solid var(--border);
  border-radius: 8px;
  /* 16px o más: iOS no hace zoom al tocar el campo. */
  font-size: 18px;
  font-family: inherit;
  font-weight: 600;
  letter-spacing: 0.12em;
  text-transform: uppercase;
}
.buscar-fila .btn {
  min-height: 44px;
}
.quien {
  margin: 0 0 4px;
  color: var(--muted);
  font-size: 13px;
}
.nota-faltantes {
  margin: 0 0 4px;
  padding: 8px 12px;
  border-radius: 8px;
  background: #fff4e5;
  color: #7a4b00;
  font-size: 14px;
}
.etiqueta {
  display: block;
  font-weight: 600;
}
.motivo {
  width: 100%;
  margin-top: 4px;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
  font-family: inherit;
}
.motivo + small {
  display: block;
  margin-top: 2px;
  color: var(--muted);
}
.motivo + small.falta {
  color: #b42318;
  font-weight: 600;
}
.contador {
  margin: 0 0 10px;
  text-align: center;
  font-weight: 600;
}
.contador .conProblema {
  color: #b42318;
}
.contador-dejados {
  margin: -6px 0 10px;
  text-align: center;
  color: var(--muted);
  font-size: 13px;
}
.dejar-pendiente {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  min-height: 40px;
  font-size: 13px;
  font-weight: 600;
  color: var(--ink);
  cursor: pointer;
  white-space: nowrap;
}
.dejar-pendiente input {
  width: 18px;
  height: 18px;
  accent-color: var(--primary);
}
.envio-dejado {
  opacity: 0.75;
}
/* En el teléfono el número del envío y "No llegó" no caben en una línea: el interruptor baja. */
.recibir-tramite :deep(.card-header) {
  flex-wrap: wrap;
  gap: 0 12px;
  padding-block: 6px;
}
.nota-dejado {
  margin: 0;
  color: var(--muted);
}
/* Blanco táctil cómodo para el teléfono. */
.boton-grande {
  width: 100%;
  min-height: 48px;
  font-size: 15px;
}
.boton-grande:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}

/* Teléfono: el resumen con el botón queda pegado abajo mientras se recorre la lista. */
@media (max-width: 899px) {
  .recibir-panel {
    position: sticky;
    bottom: 0;
    z-index: 5;
    margin: 0 -12px;
    padding: 10px 12px calc(10px + env(safe-area-inset-bottom));
    border-top: 1px solid var(--border);
    background: #fff;
    box-shadow: 0 -2px 8px rgb(45 63 74 / 0.08);
  }
  .recibir-panel .aviso {
    margin-bottom: 8px;
  }
}
/* En el panel de 320 px el texto del botón cabe en una línea. */
@media (min-width: 900px) {
  .boton-grande {
    font-size: 14px;
  }
}
</style>
