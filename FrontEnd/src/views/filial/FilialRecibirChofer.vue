<script setup>
/**
 * "Recibir envíos" de la filial: la filial de destino confirma, equipo por equipo, lo que el
 * chofer dice haberle dejado. Recién al confirmar el envío queda Recibido en la filial (o con
 * incidencia si algo vino mal), el chofer deja de responder por él y los equipos pasan a la filial.
 *
 * Se abre sobre todo en el teléfono de la filial, con la cámara apuntando al QR del chofer, y
 * también en la PC. Se llega de cinco formas, y cada una dice cómo se recibe:
 *  - ?token=…     el QR del teléfono del chofer (vía Qr), leído con «Escanear QR» (EscanerQr) o
 *                 con la cámara del teléfono, porque el QR es un enlace a esta pantalla.
 *  - ?codigo=…    el código corto, si la cámara no lee el QR (vía Codigo).
 *  - ?envio=1     desde Recepciones o un aviso, para un envío: si el chofer marcó la entrega y tiene
 *                 código, se pide su QR o su código; si no (sigue en tránsito, o lo marcó antes de
 *                 que hubiera códigos), pasa a ?envios=.
 *  - ?envios=1,2  sin el código del chofer (vía SinQr): pide motivo, que queda en el historial. Para
 *                 lo que sigue en camino (el chofer no marcó la entrega) o cuando el chofer no puede
 *                 mostrar su código.
 *  - sin nada     la bandeja: buscar el código o escanear el QR, lo que espera confirmación y lo
 *                 que sigue en camino hacia la filial.
 *
 * Lo normal es que todo llegue bien, así que cada equipo empieza en "Recibido" y solo se tocan las
 * excepciones (Incompleto, Dañado, Falta, con comentario); cada una queda como incidencia del tramo
 * del chofer. Los equipos ya reportados faltantes en el camino no se piden: entran con incidencia.
 *
 * El QR es de un solo uso: abrirlo (o escribir su código) lo toma para quien lo abre. Si ya lo
 * tomó otra persona, el servidor responde 409 "Ya lo está recibiendo {nombre}." y la pantalla
 * solo muestra ese mensaje con "Volver"; igual con un 403 (sin permiso, otra filial o su propia
 * entrega).
 *
 * Si el chofer marcó un envío que no dejó, "No llegó, dejar pendiente" lo saca de esta recepción:
 * sigue por confirmar, a cargo del chofer. Tiene que quedar al menos un envío incluido.
 */
import { computed, nextTick, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  AlertTriangle,
  ArrowLeft,
  CheckCircle2,
  QrCode,
  RefreshCw,
  Search,
  Unlock,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import EscanerQr from "@/components/chofer/EscanerQr.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EquipoVerificacionFila from "@/components/tramite/EquipoVerificacionFila.vue";
import { recepcionFilialService, VIAS_RECEPCION_FILIAL } from "@/services/recepcionFilialService";
import { RUTA_RECIBIR_CHOFER_FILIAL } from "@/config/vistasTecnologia";
import { RESULTADOS_EQUIPO } from "@/services/tramiteService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { fechaHora, haceCuanto } from "@/utils/fechas";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { MAX_CARACTERES_MOTIVO, useReglasStore } from "@/stores/reglasStore";
import "@/assets/styles/verificacion-columnas.css";

const BANDEJA = RUTA_RECIBIR_CHOFER_FILIAL;
// El mínimo de motivos y comentarios lo fija el superadministrador (Configuración › Límites de
// operación); el máximo es el largo de la columna.
const reglas = useReglasStore().reglas;
const MOTIVO_MAXIMO = MAX_CARACTERES_MOTIVO;
const CODIGO_MAXIMO = 8;

const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
// El QR o el código abren esta pantalla con cualquier sesión (el servidor registra el intento y
// responde 403): sin el permiso no se ofrece la bandeja, a la que no podría entrar.
const puedeRecibir = computed(() => auth.can("recepciones.gestionar"));
// Solo el superadministrador suelta un lote tomado (la ruta exige parametros.administrar).
const puedeLiberar = computed(() => auth.can("parametros.administrar"));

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
const envioUnico = computed(() => {
  const id = Number.parseInt(String(route.query.envio ?? ""), 10);
  return Number.isInteger(id) && id > 0 ? id : null;
});
const via = computed(() => {
  if (token.value) return VIAS_RECEPCION_FILIAL.qr;
  if (codigo.value) return VIAS_RECEPCION_FILIAL.codigo;
  return VIAS_RECEPCION_FILIAL.sinQr;
});
const sinCodigo = computed(() => via.value === VIAS_RECEPCION_FILIAL.sinQr);
// Abierta sin QR, sin código y sin envíos: la bandeja.
const sinNada = computed(
  () => !token.value && !codigo.value && !pedidos.value.length && !envioUnico.value,
);
// Se llegó con un envío que el chofer entregó con código: se pide ese código (o el QR). Dice de
// quién es y si venció. Vacío si no aplica.
const avisoCodigo = ref("");
// Los envíos de avisoCodigo, para ofrecer recibirlos sin código si el chofer no puede mostrarlo.
const idsDelAviso = ref([]);
const pideCodigo = computed(() => sinNada.value || Boolean(avisoCodigo.value));

// Desde un aviso (campana, toast o lista) se llega con ?foco=codigo: cuando aparece "Código del
// chofer", el cursor queda ahí. Una vez por URL, para no robar el foco en cada recarga.
let enfocadoEn = "";
watch(
  [pideCodigo, () => route.fullPath],
  async ([pide]) => {
    if (!pide || route.query.foco !== "codigo" || enfocadoEn === route.fullPath) return;
    enfocadoEn = route.fullPath;
    await nextTick();
    const campo = document.getElementById("codigo-chofer");
    campo?.focus();
    campo?.scrollIntoView({ block: "center", behavior: "smooth" });
  },
  { immediate: true },
);

const cargando = ref(false);
const enviando = ref(false);
const error = ref("");
const fallaCarga = ref(false);
const vencido = ref(false);
// QR de un solo uso: el lote lo tomó otra persona (409 "Ya lo está recibiendo {nombre}.") o este
// usuario no puede recibirlo (403: sin permiso, otra filial o su propia entrega). Es el mensaje
// del servidor, tal cual; no se ofrece otro código, ni motivo, ni otra vía: solo volver.
const bloqueo = ref("");
const envios = ref([]);
// El lote abierto por QR o código: su token es el que se manda al confirmar (también con código).
const lote = ref(null);
const motivo = ref("");
const motivoTocado = ref(false);
const codigoEscrito = ref("");
// La cámara abierta para leer el QR del chofer (EscanerQr).
const escaneando = ref(false);
// Lo verificado, por equipo: { resultado, comentario }. Vive fuera de la lista para que una
// recarga (409, 400) no borre lo que ya se marcó.
const verificacion = reactive({});
// Los envíos que la filial deja fuera porque no llegaron, por envioId. También sobreviven a una
// recarga; se limpian al abrir otra entrega.
const dejados = reactive({});
// La bandeja (sin nada en la URL): { porConfirmar: [lote], enTransito: [envío] }.
const bandeja = ref({ porConfirmar: [], enTransito: [] });
const cargandoBandeja = ref(false);
const liberando = ref(null);

const estado = (equipo) => verificacion[equipo.envioEquipoId];
// Dejar uno pendiente solo tiene sentido en una entrega que el chofer marcó (QR o código) y con
// más de un envío: con uno solo, lo que corresponde es no confirmar.
const puedeDejar = computed(() => !sinCodigo.value && envios.value.length > 1);
const dejado = (envio) => puedeDejar.value && Boolean(dejados[envio.envioId]);
const incluidos = computed(() => envios.value.filter((x) => !dejado(x)));
const pendientesDejados = computed(() => envios.value.filter((x) => dejado(x)));
const equipos = computed(() => incluidos.value.flatMap((x) => x.equipos ?? []));
const faltantesPrevios = computed(() =>
  incluidos.value.reduce((total, x) => total + (x.equiposFaltantes ?? 0), 0),
);
const comentarioValido = (v) =>
  v.resultado === "Recibido" || v.comentario.trim().length >= reglas.minCaracteresMotivo;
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
    (motivoLimpio.value.length >= reglas.minCaracteresMotivo &&
      motivoLimpio.value.length <= MOTIVO_MAXIMO),
);
const listo = computed(
  () =>
    incluidos.value.length > 0 &&
    equipos.value.every((x) => comentarioValido(estado(x))) &&
    motivoValido.value,
);

// Cabecera: quién lo trae, cuándo lo dejó y cuántos envíos son.
const choferes = computed(() => [...new Set(envios.value.map((x) => x.chofer).filter(Boolean))]);
const entregadoEn = computed(() => {
  const fechas = envios.value
    .map((x) => x.entregadoEn)
    .filter(Boolean)
    .sort((a, b) => new Date(a) - new Date(b));
  return fechas[0] ?? null;
});
const textoVia = computed(() => {
  if (via.value === VIAS_RECEPCION_FILIAL.qr) return "QR del chofer";
  if (via.value === VIAS_RECEPCION_FILIAL.codigo) return `Código ${codigo.value}`;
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
    ? "1 equipo ya reportado como faltante en el camino: entra con incidencia."
    : `${n} equipos ya reportados como faltantes en el camino: entran con incidencia.`;
const listaEnvios = (lista) => lista.map((x) => x.numeroEnvio).join(", ");
const rutaSinCodigo = (ids) => ({ path: BANDEJA, query: { envios: ids.join(",") } });

// La URL la cambia la pantalla al quitar lo que ya no está pendiente; eso no pide recargar.
let urlPropia = false;

/** Deja en la URL solo los envíos que siguen pendientes. */
function ajustarUrl(ids) {
  // Si no queda ninguno la URL no se toca: así el aviso dice que ya no esperan, no que no se eligió nada.
  if (!ids.length || ids.length === pedidos.value.length) return;
  urlPropia = true;
  router.replace({ query: { envios: ids.join(",") } });
}

/** El lote del QR o del código. Vencido no se recibe con él: el chofer genera otro, o sin código. */
function delLote(data) {
  lote.value = data;
  vencido.value = Boolean(data.vencido);
  if (vencido.value) return [];
  return (data.envios ?? []).map((x) => ({ ...x, chofer: x.chofer || data.chofer }));
}

/** Todo lo que la filial puede recibir sin código: lo que el chofer marcó y lo que sigue en camino. */
function sinCodigoDe(data) {
  return [
    ...(data.porConfirmar ?? []).flatMap((l) =>
      (l.envios ?? []).map((x) => ({ ...x, chofer: x.chofer || l.chofer })),
    ),
    ...(data.enTransito ?? []),
  ];
}

/**
 * ?envio=: si el chofer lo entregó con código, se pide ese código; si no tiene (sigue en camino,
 * o lo marcó antes de que hubiera códigos), se recibe sin código con motivo. Devuelve null si
 * cambió la URL (la recarga la hace el watch de la ruta).
 */
async function deUnEnvio(id) {
  const { data } = await recepcionFilialService.pendientes();
  const conCodigo = (data.porConfirmar ?? []).find(
    (l) => l.tieneCodigo && (l.envios ?? []).some((x) => x.envioId === id),
  );
  if (conCodigo) {
    idsDelAviso.value = [id];
    const numero = conCodigo.envios.find((x) => x.envioId === id)?.numeroEnvio ?? "";
    avisoCodigo.value =
      `El envío ${numero} lo entregó ${conCodigo.chofer}. Escanea el QR que muestra su teléfono o escribe el código de la entrega.` +
      (conCodigo.vencido ? " Su código venció: pídele que genere uno nuevo." : "");
    return [];
  }
  if (sinCodigoDe(data).some((x) => x.envioId === id)) {
    await router.replace({ query: { envios: String(id) } });
    return null;
  }
  return [];
}

async function traer() {
  if (token.value) return delLote((await recepcionFilialService.loteToken(token.value)).data);
  if (codigo.value) return delLote((await recepcionFilialService.loteCodigo(codigo.value)).data);
  if (envioUnico.value) return deUnEnvio(envioUnico.value);
  if (!pedidos.value.length) return [];
  const { data } = await recepcionFilialService.pendientes();
  const quedan = sinCodigoDe(data).filter((x) => pedidos.value.includes(x.envioId));
  ajustarUrl(quedan.map((x) => x.envioId));
  return quedan;
}

async function cargarBandeja() {
  cargandoBandeja.value = true;
  try {
    const { data } = await recepcionFilialService.pendientes();
    bandeja.value = { porConfirmar: data.porConfirmar ?? [], enTransito: data.enTransito ?? [] };
  } catch (e) {
    // Sin el permiso (abrió el QR con otra sesión) no hay bandeja que mostrar: solo el buscador.
    if (e.response?.status !== 403)
      ui.notify(e.userMessage || "No fue posible cargar lo pendiente de recibir.", "error");
  } finally {
    cargandoBandeja.value = false;
  }
}

// Cada carga lleva un número: si la URL cambia mientras llega la respuesta (?envio= que pasa a
// ?envios=), la carga vieja no pisa lo que trae la nueva.
let cargaActual = 0;

/**
 * conservarError: la recarga tras un envío fallido no tapa el mensaje del servidor ("ya lo recibió
 * {nombre}"). Si además falla (p. ej. 404: otra persona confirmó y el QR ya no existe), se sigue
 * viendo ese mensaje con el camino de vuelta a la bandeja.
 */
async function cargar({ conservarError = false } = {}) {
  const id = ++cargaActual;
  fallaCarga.value = false;
  vencido.value = false;
  bloqueo.value = "";
  avisoCodigo.value = "";
  idsDelAviso.value = [];
  lote.value = null;
  if (sinNada.value) {
    envios.value = [];
    cargando.value = false;
    if (puedeRecibir.value) await cargarBandeja();
    return;
  }
  cargando.value = !envios.value.length;
  try {
    const quedan = await traer();
    if (id !== cargaActual || quedan === null) return;
    // Todo empieza en "Recibido": lo normal es que llegue bien. Lo ya marcado se conserva.
    for (const equipo of quedan.flatMap((x) => x.equipos ?? []))
      verificacion[equipo.envioEquipoId] ??= { resultado: "Recibido", comentario: "" };
    envios.value = quedan;
  } catch (e) {
    if (id !== cargaActual) return;
    envios.value = [];
    const status = e.response?.status;
    // Tomado por otro, sin permiso u otra filial: el mensaje del servidor, sin más opciones. Tras
    // un Recibir fallido se conserva el mensaje de ese Recibir.
    if (status === 409 || status === 403) {
      bloqueo.value =
        (conservarError && error.value) || e.userMessage || "No puedes recibir esta entrega.";
      error.value = "";
      return;
    }
    if (!conservarError || !error.value)
      error.value = e.userMessage || "No fue posible cargar la entrega del chofer.";
    // Un 404 es una respuesta (el código no existe, ya se confirmó): no se ofrece reintentar.
    // Sin respuesta, sí.
    fallaCarga.value = !e.response;
  } finally {
    if (id === cargaActual) cargando.value = false;
  }
}

function buscarCodigo() {
  const valor = codigoEscrito.value.trim().toUpperCase();
  if (!valor) return;
  router.push({ query: { codigo: valor } });
}

// Tras pedirle al chofer un código nuevo, se escanea o se escribe ese.
function buscarOtroCodigo() {
  codigoEscrito.value = "";
  router.push({ query: {} });
}

/**
 * El superadministrador suelta un lote tomado: quien lo tomó deja de poder confirmarlo; el código
 * no cambia y el chofer lo vuelve a mostrar. Va por el primer envío: el servidor suelta todo el lote.
 */
async function liberar(l) {
  if (liberando.value) return;
  const ok = await confirmAction({
    title: "Liberar la entrega",
    text: `${l.escaneadoPor} dejará de poder confirmar. El chofer podrá mostrar su código otra vez.`,
    confirmText: "Sí, liberar",
    icon: "warning",
  });
  if (!ok) return;
  liberando.value = l.envios[0].envioId;
  try {
    await recepcionFilialService.liberarPorEnvio(l.envios[0].envioId);
    ui.notify("Entrega liberada. Cualquiera de la filial puede recibirla.", "success");
  } catch (e) {
    // 409: ya no estaba tomado (venció, se confirmó o lo liberó otro); la recarga lo muestra.
    ui.notify(e.userMessage || "No fue posible liberar la entrega.", "error");
  } finally {
    liberando.value = null;
    await cargarBandeja();
  }
}

function resumenHtml() {
  const partes = [
    `<p>Recibes ${incluidos.value.length} envío(s) con ${equipos.value.length} equipo(s) por verificar` +
      (choferes.value.length
        ? ` de <strong>${escapeHtml(choferes.value.join(", "))}</strong>`
        : "") +
      ".</p>",
  ];
  if (excepciones.value.length) {
    const items = excepciones.value
      .map(
        (x) =>
          `<li><strong>${escapeHtml(textoResultado(x.resultado))}</strong> · ${escapeHtml(x.envio.numeroEnvio)} · ${escapeHtml(x.equipo.tipoEquipo)} (${escapeHtml(x.equipo.serial || x.equipo.etiqueta || "sin serial")}): ${escapeHtml(x.comentario.trim())}</li>`,
      )
      .join("");
    partes.push(
      `<p>${excepciones.value.length} equipo(s) quedarán reportados con problema, a cuenta del chofer:</p>` +
        `<ul style="text-align:left;margin:0 0 12px;padding-left:20px">${items}</ul>`,
    );
  } else if (equipos.value.length) {
    partes.push("<p>Todos los equipos llegaron bien.</p>");
  }
  if (faltantesPrevios.value)
    partes.push(`<p>${escapeHtml(textoFaltantes(faltantesPrevios.value))}</p>`);
  if (pendientesDejados.value.length)
    partes.push(
      `<p><strong>${escapeHtml(listaEnvios(pendientesDejados.value))}</strong>: ` +
        (pendientesDejados.value.length === 1
          ? "no llegó; queda pendiente, a cargo del chofer.</p>"
          : "no llegaron; quedan pendientes, a cargo del chofer.</p>"),
    );
  partes.push(
    sinCodigo.value
      ? `<p>Lo recibes sin el código del chofer. Motivo: ${escapeHtml(motivoLimpio.value)}</p>`
      : via.value === VIAS_RECEPCION_FILIAL.qr
        ? "<p>Lo recibes con el QR del chofer.</p>"
        : `<p>Lo recibes con el código <strong>${escapeHtml(codigo.value)}</strong> del chofer.</p>`,
  );
  partes.push("<p>Desde este momento la filial responde por lo recibido.</p>");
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
    await recepcionFilialService.recibir({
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
      // Con QR o con código va el token del lote: el código solo sirvió para encontrarlo.
      token: sinCodigo.value ? null : (lote.value?.token ?? token.value) || null,
      motivo: sinCodigo.value ? motivoLimpio.value : null,
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Recibido. Los equipos quedaron en la filial.", "success");
    notifyNotificationsChanged();
    router.push(BANDEJA);
  } catch (e) {
    // El mensaje del servidor, tal cual ("ya lo recibió {nombre}", el código venció…). Lo marcado
    // no se toca. Un 409 o un 400 es que algo cambió: se recarga para ver lo que queda.
    error.value = e.userMessage || "No fue posible registrar la recepción.";
    const status = e.response?.status;
    // 403: no puede recibirla (sin permiso, otra filial o su propia entrega): nada que reintentar.
    if (status === 403) {
      bloqueo.value = error.value;
      error.value = "";
      envios.value = [];
    } else if (status === 409 || status === 400) await cargar({ conservarError: true });
  } finally {
    enviando.value = false;
  }
}

/**
 * A la pantalla de la que se vino; si se abrió directo (la cámara leyó el QR), a la bandeja, o al
 * inicio de su módulo si no tiene el permiso de recibir.
 */
function volver() {
  if (window.history.state?.back) router.back();
  else router.push(puedeRecibir.value ? BANDEJA : auth.moduloInicio);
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
// Al volver a la pestaña la bandeja puede haber cambiado (otro de la filial recibió, el chofer marcó).
useRefrescoAlVolver(() => {
  if (sinNada.value && puedeRecibir.value) cargarBandeja();
});
</script>

<template>
  <div class="recibir-chofer-filial">
    <PageHeader
      title="Recibir envíos"
      subtitle="Revisa lo que el chofer dejó en la filial y confirma que lo recibiste"
    >
      <router-link v-if="puedeRecibir && !sinNada" :to="BANDEJA" class="btn btn-ghost">
        <ArrowLeft :size="15" /> Volver a la bandeja
      </router-link>
    </PageHeader>

    <div v-if="cargando" class="page-loading">Cargando la entrega del chofer…</div>

    <!-- QR de un solo uso: lo está recibiendo otra persona, o este usuario no puede recibirlo.
         El mensaje del servidor tal cual; ni otro código, ni motivo, ni otra vía. -->
    <BaseCard v-else-if="bloqueo">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> {{ bloqueo }}
      </p>
      <button type="button" class="btn btn-primary boton-grande" @click="volver">
        <ArrowLeft :size="18" /> Volver
      </button>
    </BaseCard>

    <!-- El QR o el código venció: el chofer genera otro, o la filial recibe sin código con motivo. -->
    <BaseCard v-else-if="vencido">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> El código venció. Pídele al chofer que
        genere uno nuevo o, si no puede, recíbelo sin código indicando el motivo.
      </p>
      <div class="acciones-vacio">
        <button type="button" class="btn btn-primary" @click="buscarOtroCodigo">
          <QrCode :size="15" /> Escanear o escribir el código nuevo
        </button>
        <router-link
          v-if="lote?.envios?.length"
          :to="rutaSinCodigo(lote.envios.map((x) => x.envioId))"
          class="btn btn-secondary"
        >
          Recibir sin código
        </router-link>
      </div>
    </BaseCard>

    <!-- La bandeja, o un envío que el chofer entregó con código, o un código que no se encontró:
         se escanea el QR o se escribe el código que muestra el chofer. -->
    <template v-else-if="pideCodigo || (codigo && !envios.length)">
      <BaseCard title="Buscar la entrega">
        <p v-if="error" class="aviso" role="alert">
          <AlertTriangle :size="18" aria-hidden="true" /> {{ error }}
        </p>
        <p v-if="avisoCodigo" class="aviso info guia">{{ avisoCodigo }}</p>
        <p class="ayuda">
          Toca «Escanear QR» y apunta la cámara al QR que muestra el teléfono del chofer. Si la
          cámara no lo lee, escribe el código que aparece debajo del QR.
        </p>
        <button
          type="button"
          class="btn btn-primary boton-grande escanear"
          @click="escaneando = true"
        >
          <QrCode :size="20" /> Escanear QR
        </button>
        <form class="buscar-codigo" @submit.prevent="buscarCodigo">
          <label for="codigo-chofer" class="etiqueta">Código del chofer</label>
          <div class="buscar-fila">
            <input
              id="codigo-chofer"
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
        <p v-if="idsDelAviso.length" class="sin-codigo">
          ¿El chofer no puede mostrar su código?
          <router-link :to="rutaSinCodigo(idsDelAviso)">Recibir sin código</router-link>
        </p>
      </BaseCard>

      <template v-if="sinNada && puedeRecibir">
        <BaseCard title="Esperando que la recibas">
          <template #actions>
            <button
              type="button"
              class="btn btn-ghost"
              :disabled="cargandoBandeja"
              @click="cargarBandeja"
            >
              <RefreshCw :size="15" /> Actualizar
            </button>
          </template>
          <p v-if="!bandeja.porConfirmar.length" class="vacio">
            {{ cargandoBandeja ? "Cargando…" : "Ningún chofer ha marcado una entrega aquí." }}
          </p>
          <div
            v-for="(l, i) in bandeja.porConfirmar"
            :key="`${l.chofer}-${l.entregadoEn}-${i}`"
            class="lote"
          >
            <p class="lote-titulo">
              <strong>{{ l.chofer }}</strong> · {{ l.envios.length }} envío(s)
              <small v-if="l.entregadoEn">
                · entregó {{ fechaHora(l.entregadoEn) }} ({{ haceCuanto(l.entregadoEn) }})</small
              >
            </p>
            <p class="lote-envios">{{ listaEnvios(l.envios) }}</p>
            <p v-if="l.escaneadoPor" class="lote-nota">
              Lo está recibiendo <strong>{{ l.escaneadoPor }}</strong
              >.
            </p>
            <p v-else-if="!l.tieneCodigo" class="lote-nota">
              Lo marcó sin código: el chofer puede mostrarlo desde «Mis envíos», o recíbelo sin
              código.
            </p>
            <p v-else-if="l.vencido" class="lote-nota">
              Su código venció: el chofer puede generar otro.
            </p>
            <p v-else class="lote-nota">Pídele al chofer que te muestre su QR o su código.</p>
            <div class="lote-acciones">
              <button
                v-if="l.escaneadoPor && puedeLiberar"
                type="button"
                class="btn btn-secondary"
                :disabled="liberando === l.envios[0].envioId"
                @click="liberar(l)"
              >
                <Unlock :size="15" /> Liberar
              </button>
              <router-link
                v-if="!l.escaneadoPor"
                :to="rutaSinCodigo(l.envios.map((x) => x.envioId))"
                class="btn btn-secondary"
              >
                Recibir sin código
              </router-link>
            </div>
          </div>
        </BaseCard>

        <BaseCard v-if="bandeja.enTransito.length" title="En camino hacia la filial">
          <p class="ayuda">
            El chofer todavía no marcó la entrega. Si ya llegó, recíbelo sin código indicando el
            motivo.
          </p>
          <div v-for="envio in bandeja.enTransito" :key="envio.envioId" class="lote">
            <p class="lote-titulo">
              <strong>{{ envio.numeroEnvio }}</strong>
              <small>
                · {{ envio.chofer ? `con ${envio.chofer}` : "sin chofer interno" }} ·
                {{ envio.equipos?.length ?? 0 }} equipo(s)</small
              >
            </p>
            <div class="lote-acciones">
              <router-link :to="rutaSinCodigo([envio.envioId])" class="btn btn-secondary">
                Recibir sin código
              </router-link>
            </div>
          </div>
        </BaseCard>
      </template>
    </template>

    <BaseCard v-else-if="!envios.length">
      <p class="aviso" role="alert">
        {{
          error ||
          (token || pedidos.length || envioUnico
            ? "Ninguno de estos envíos sigue esperando que lo recibas."
            : "No se eligió ningún envío para recibir.")
        }}
      </p>
      <div class="acciones-vacio">
        <button v-if="fallaCarga" type="button" class="btn btn-secondary" @click="cargar">
          <RefreshCw :size="15" /> Reintentar
        </button>
        <router-link v-if="puedeRecibir" :to="BANDEJA" class="btn btn-primary">
          Ir a la bandeja
        </router-link>
      </div>
    </BaseCard>

    <!-- En el teléfono una columna con el botón pegado abajo; desde 900 px los equipos a la
         izquierda y el resumen fijo a la derecha (verificacion-columnas.css). -->
    <div v-else class="verificacion-columnas">
      <div class="verificacion-lista">
        <BaseCard>
          <dl class="cabecera">
            <div>
              <dt>Chofer</dt>
              <dd>{{ choferes.join(", ") || "—" }}</dd>
            </div>
            <div>
              <dt>Entregó</dt>
              <dd v-if="entregadoEn">
                {{ fechaHora(entregadoEn) }} <small>({{ haceCuanto(entregadoEn) }})</small>
              </dd>
              <dd v-else>Sin marcar: sigue en tránsito</dd>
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

        <BaseCard v-if="sinCodigo" title="Recibir sin el código del chofer">
          <label for="motivo-sin-codigo" class="etiqueta"
            >Indica por qué lo recibes sin el QR ni el código del chofer; quedará en el
            historial.</label
          >
          <textarea
            id="motivo-sin-codigo"
            v-model="motivo"
            class="motivo"
            rows="2"
            :maxlength="MOTIVO_MAXIMO"
            placeholder="Ej.: al chofer se le descargó el teléfono"
            :aria-invalid="motivoTocado && !motivoValido"
            aria-describedby="motivo-ayuda"
            @blur="motivoTocado = true"
          />
          <small id="motivo-ayuda" :class="{ falta: motivoTocado && !motivoValido }"
            >Obligatorio: de {{ reglas.minCaracteresMotivo }} a {{ MOTIVO_MAXIMO }} caracteres ·
            {{ motivo.length }}/{{ MOTIVO_MAXIMO }}</small
          >
        </BaseCard>

        <BaseCard
          v-for="envio in envios"
          :key="envio.envioId"
          :title="envio.numeroEnvio"
          :class="{ 'envio-dejado': dejado(envio) }"
        >
          <template v-if="puedeDejar" #actions>
            <label class="dejar-pendiente">
              <input v-model="dejados[envio.envioId]" type="checkbox" />
              No llegó, dejar pendiente
            </label>
          </template>
          <p v-if="choferes.length > 1" class="quien">
            Lo trae {{ envio.chofer || "—" }}
            <template v-if="envio.entregadoEn">
              · entregó {{ fechaHora(envio.entregadoEn) }}</template
            >
            <template v-else> · sin marcar la entrega</template>
          </p>
          <p v-if="dejado(envio)" class="nota-dejado">
            No se recibe ahora: queda pendiente, a cargo del chofer, y se recibe cuando llegue.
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
          }}, a cargo del chofer
        </p>
        <p v-if="!incluidos.length" class="aviso" role="alert">
          Incluye al menos un envío para confirmar. Si no llegó ninguno, no confirmes: siguen a
          cargo del chofer.
        </p>
        <p v-else-if="sinCodigo && motivoTocado && !motivoValido" class="aviso" role="alert">
          Escribe el motivo para recibir sin el código.
        </p>
        <p v-if="error" class="aviso" role="alert">{{ error }}</p>
        <button
          type="button"
          class="btn btn-accion boton-grande"
          :disabled="!listo || enviando"
          @click="confirmar"
        >
          <CheckCircle2 :size="18" /> {{ enviando ? "Guardando…" : textoBoton }}
        </button>
      </div>
    </div>

    <!-- Cámara del teléfono de la filial: un QR del chofer abre esta misma pantalla con su token. -->
    <EscanerQr v-if="escaneando" destino="filial" @cerrar="escaneando = false" />
  </div>
</template>

<style scoped>
/* La cabecera del layout general mide 68 px: el panel fijo queda justo debajo. */
.recibir-chofer-filial {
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
/* Mismos tonos que Recibir del chofer de la sede y las pantallas del teléfono (pantalla-movil.css). */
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
.aviso.info.guia {
  margin-bottom: 12px;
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
.sin-codigo {
  margin: 14px 0 0;
  color: var(--muted);
}
.vacio {
  margin: 0;
  color: var(--muted);
}
/* Cada lote o envío de la bandeja: quién, qué y qué se puede hacer. */
.lote + .lote {
  margin-top: 12px;
  padding-top: 12px;
  border-top: 1px solid var(--border);
}
.lote p {
  margin: 0;
  overflow-wrap: anywhere;
}
.lote small,
.lote-envios,
.lote-nota {
  color: var(--muted);
}
.lote-nota {
  margin-top: 2px !important;
  font-size: 14px;
}
.lote-acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 8px;
}
.lote-acciones .btn {
  min-height: 40px;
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
.recibir-chofer-filial :deep(.card-header) {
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
