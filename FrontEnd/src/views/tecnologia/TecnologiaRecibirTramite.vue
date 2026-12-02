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
 *  - ?envio=1     desde la bandeja o un aviso, para un envío: si Trámite y Archivo lo entregó (tiene
 *                 traslado activo) se pide su QR o su código, como sin nada en la URL; si el
 *                 servidor lo lista sin traslado (huérfano, pendientes.sinDeclarar), pasa a ?envios=.
 *  - ?envios=1,2  sin el código de Trámite (vía SinQr), solo para huérfanos: pide motivo, que queda
 *                 en el historial. Lo que tiene traslado activo no se recibe así (el servidor lo
 *                 rechaza): si el código venció, Trámite genera uno nuevo.
 *
 * Lo normal es que todo llegue bien, así que cada equipo empieza en "Recibido" y solo se tocan las
 * excepciones; el que ya traía un daño o le faltaba algo de un tramo anterior empieza con ese
 * problema escrito; si soporte lo deja tal cual, no se reporta de nuevo a Trámite (sinCambios).
 * Los equipos ya reportados faltantes no se piden: entran con incidencia.
 *
 * El QR es de un solo uso: abrirlo (o escribir su código) lo toma para quien lo abre. Si ya lo
 * tomó otra persona, el servidor responde 409 "Ya lo está recibiendo {nombre}." y la pantalla
 * solo muestra ese mensaje con "Volver"; igual con un 403 (sin permiso o su propia entrega).
 *
 * Si Trámite marcó un envío que no trajo, "No llegó, dejar pendiente" lo saca de esta recepción:
 * sigue por confirmar, a cargo de Trámite. Tiene que quedar al menos un envío incluido.
 */
import { computed, nextTick, reactive, ref, watch } from "vue";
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
import { envioService } from "@/services/envioService";
import { catalogoService } from "@/services/catalogoService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { fechaHora, haceCuanto } from "@/utils/fechas";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { MAX_CARACTERES_MOTIVO, useReglasStore } from "@/stores/reglasStore";
import "@/assets/styles/verificacion-columnas.css";

const BANDEJA = "/tecnologia/revision";
// El mínimo de motivos y comentarios lo fija el superadministrador (Configuración › Límites de
// operación); el máximo es el largo de la columna.
const reglas = useReglasStore().reglas;
const MOTIVO_MAXIMO = MAX_CARACTERES_MOTIVO;
const COMENTARIO_MAXIMO = MAX_CARACTERES_MOTIVO;
const CODIGO_MAXIMO = 8;

const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
// El QR o el código abren esta pantalla con cualquier sesión (el servidor registra el intento y
// responde 403): sin el permiso no se ofrece la bandeja, a la que no podría entrar.
const puedeRecibir = computed(() => auth.can("recepciones.gestionar"));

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
  if (token.value) return VIAS_RECEPCION_TRAMITE.qr;
  if (codigo.value) return VIAS_RECEPCION_TRAMITE.codigo;
  return VIAS_RECEPCION_TRAMITE.sinQr;
});
const sinCodigo = computed(() => via.value === VIAS_RECEPCION_TRAMITE.sinQr);
// Abierta sin QR, sin código y sin envíos (el botón "Recibir de Trámite" de la bandeja): se pide
// el código que muestra el teléfono de Trámite.
const sinNada = computed(
  () => !token.value && !codigo.value && !pedidos.value.length && !envioUnico.value,
);
// Por qué se pide el código cuando se llegó con un envío que Trámite y Archivo entregó: de quién
// es, y si su código venció. Vacío si no aplica.
const avisoCodigo = ref("");
const pideCodigo = computed(() => sinNada.value || Boolean(avisoCodigo.value));

// Desde un aviso (campana, toast o lista) se llega con ?foco=codigo: cuando aparece "Código de la
// entrega", el cursor queda ahí. Una vez por URL, para no robar el foco en cada recarga.
let enfocadoEn = "";
watch(
  [pideCodigo, () => route.fullPath],
  async ([pide]) => {
    if (!pide || route.query.foco !== "codigo" || enfocadoEn === route.fullPath) return;
    enfocadoEn = route.fullPath;
    await nextTick();
    const campo = document.getElementById("codigo-entrega");
    campo?.focus();
    campo?.scrollIntoView({ block: "center", behavior: "smooth" });
  },
  { immediate: true },
);
// Se llegó con un envío que Trámite y Archivo recogió y todavía lleva (RECIBIDO_TRAMITE_ARCHIVO con
// traslado activo): no está en ninguna lista de pendientes porque aún no marcó la entrega, y no se
// recibe hasta que la marque. Vacío si no aplica.
const avisoLleva = ref("");
const LLEVA_TRAMITE =
  "Trámite y Archivo todavía lo lleva: se recibe cuando marque «Entregué en Tecnología» y te muestre su código.";

const cargando = ref(false);
const enviando = ref(false);
const error = ref("");
const fallaCarga = ref(false);
const vencido = ref(false);
// QR de un solo uso: el lote lo tomó otra persona (409 "Ya lo está recibiendo {nombre}.") o este
// usuario no puede recibirlo (403: sin permiso o su propia entrega). Es el mensaje del servidor,
// tal cual; no se ofrece otro código, ni motivo, ni otra vía: solo volver. Vacío si no aplica.
const bloqueo = ref("");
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

/**
 * Un lote del QR o del código. Si venció no se recibe: Trámite y Archivo genera uno nuevo. No se
 * ofrece recibirlo sin código: lo que tiene traslado activo solo se recibe con su código.
 */
function delLote(data) {
  vencido.value = Boolean(data.vencido);
  return vencido.value ? [] : (data.envios ?? []);
}

/** "El envío X lo entregó Fulano: …", para pedir el código de lo que Trámite entregó. */
function textoConCodigo(conCodigo, lotes) {
  const numeros = conCodigo.map((x) => x.numeroEnvio).join(", ");
  const quienes = [...new Set(conCodigo.map((x) => x.entregadoPor).filter(Boolean))];
  const quien = quienes.join(", ") || "Trámite y Archivo";
  const sujeto =
    conCodigo.length === 1 ? `El envío ${numeros} lo entregó` : `Los envíos ${numeros} los entregó`;
  const vencio = lotes.some((x) => x.tieneCodigo && x.vencido)
    ? " Su código venció: pídele a Trámite y Archivo que genere uno nuevo."
    : "";
  return `${sujeto} ${quien}. Escanea el QR que muestra su teléfono o escribe el código de la entrega.${vencio}`;
}

/** Los lotes por confirmar que contienen alguno de estos envíos, y esos envíos. */
function conTraslado(data, ids) {
  const lotes = (data.porConfirmar ?? []).filter((lote) =>
    (lote.envios ?? []).some((x) => ids.includes(x.envioId)),
  );
  const conCodigo = lotes
    .flatMap((lote) => lote.envios ?? [])
    .filter((x) => ids.includes(x.envioId));
  return { lotes, conCodigo };
}

/**
 * Si el envío sigue en RECIBIDO_TRAMITE_ARCHIVO: no es huérfano (no salió en sinDeclarar), así que
 * Trámite lo lleva y aún no marcó la entrega. Si no se puede averiguar, false: queda el aviso general.
 */
async function laLlevaTramite(id) {
  try {
    const [{ data: envio }, estados] = await Promise.all([
      envioService.get(id),
      catalogoService.allStates(),
    ]);
    const codigoEstado = estados.find((x) => x.estadoEnvioId === envio.estadoEnvioId)?.codigo;
    return codigoEstado === "RECIBIDO_TRAMITE_ARCHIVO";
  } catch {
    return false;
  }
}

/**
 * ?envio=: si el servidor lo lista sin traslado (huérfano), se recibe sin código con motivo; si
 * Trámite y Archivo lo entregó, se pide su código; si todavía lo lleva sin marcar la entrega, se
 * dice eso. Devuelve null si cambió la URL (la recarga la hace el watch de la ruta).
 */
async function deUnEnvio(id) {
  const { data } = await recepcionTramiteService.pendientes();
  if ((data.sinDeclarar ?? []).some((x) => x.envioId === id)) {
    await router.replace({ query: { envios: String(id) } });
    return null;
  }
  const { lotes, conCodigo } = conTraslado(data, [id]);
  if (conCodigo.length) avisoCodigo.value = textoConCodigo(conCodigo, lotes);
  else if (await laLlevaTramite(id)) avisoLleva.value = LLEVA_TRAMITE;
  return [];
}

async function traer() {
  if (token.value) return delLote((await recepcionTramiteService.loteToken(token.value)).data);
  if (codigo.value) return delLote((await recepcionTramiteService.loteCodigo(codigo.value)).data);
  if (envioUnico.value) return deUnEnvio(envioUnico.value);
  if (!pedidos.value.length) return [];
  const { data } = await recepcionTramiteService.pendientes();
  // Sin código solo se recibe lo huérfano (sin traslado de Trámite activo). Lo que Trámite entregó
  // se recibe con su código: si no queda nada más, se pide; si quedan huérfanos, se avisa.
  const quedan = (data.sinDeclarar ?? []).filter((x) => pedidos.value.includes(x.envioId));
  const { lotes, conCodigo } = conTraslado(data, pedidos.value);
  if (conCodigo.length && !quedan.length) avisoCodigo.value = textoConCodigo(conCodigo, lotes);
  else if (conCodigo.length)
    ui.notify(
      `${conCodigo.map((x) => x.numeroEnvio).join(", ")}: lo tiene Trámite y Archivo; recíbelo con su QR o su código.`,
      "warning",
    );
  ajustarUrl(quedan.map((x) => x.envioId));
  return quedan;
}

// Cada carga lleva un número: si la URL cambia mientras llega la respuesta (?envio= que pasa a
// ?envios=), la carga vieja no pisa lo que trae la nueva.
let cargaActual = 0;

/**
 * conservarError: la recarga tras un envío fallido no tapa el mensaje del servidor ("ya lo confirmó
 * {nombre}"). Si además falla (p. ej. 404: otro de soporte confirmó y el QR ya no existe), se sigue
 * viendo ese mensaje con el camino de vuelta a la bandeja.
 */
async function cargar({ conservarError = false } = {}) {
  const id = ++cargaActual;
  fallaCarga.value = false;
  vencido.value = false;
  bloqueo.value = "";
  avisoCodigo.value = "";
  avisoLleva.value = "";
  if (sinNada.value) {
    envios.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = !envios.value.length;
  try {
    const quedan = await traer();
    if (id !== cargaActual || quedan === null) return;
    for (const equipo of quedan.flatMap((x) => x.equipos ?? []))
      verificacion[equipo.envioEquipoId] ??= estadoInicial(equipo);
    envios.value = quedan;
  } catch (e) {
    if (id !== cargaActual) return;
    envios.value = [];
    const status = e.response?.status;
    // Tomado por otro o sin permiso: el mensaje del servidor, sin más opciones. Tras un Recibir
    // fallido se conserva el mensaje de ese Recibir.
    if (status === 409 || status === 403) {
      bloqueo.value =
        (conservarError && error.value) || e.userMessage || "No puedes recibir esta entrega.";
      error.value = "";
      return;
    }
    if (!conservarError || !error.value)
      error.value = e.userMessage || "No fue posible cargar la entrega de Trámite y Archivo.";
    // Un 404 o 409 es una respuesta (el código no existe, ya se confirmó): no se ofrece
    // reintentar. Sin respuesta, sí.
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

// Tras pedirle a Trámite un código nuevo, se escanea o se escribe ese.
function buscarOtroCodigo() {
  codigoEscrito.value = "";
  router.push({ query: {} });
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
    // 403: no puede recibirla (sin permiso o su propia entrega): no hay nada que reintentar.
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
</script>

<template>
  <div class="recibir-tramite">
    <PageHeader
      title="Recibir de Trámite"
      subtitle="Revisa lo que Trámite y Archivo dejó en Tecnología y confirma que lo recibiste"
    >
      <router-link v-if="puedeRecibir" :to="BANDEJA" class="btn btn-ghost">
        <ArrowLeft :size="15" /> Volver a la bandeja
      </router-link>
    </PageHeader>

    <div v-if="cargando" class="page-loading">Cargando la entrega de Trámite y Archivo…</div>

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

    <!-- El QR o el código venció: solo Trámite puede generar uno nuevo. Sin código no se recibe. -->
    <BaseCard v-else-if="vencido">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> El código venció. Pídele a Trámite y Archivo
        que genere uno nuevo.
      </p>
      <div class="acciones-vacio">
        <button type="button" class="btn btn-primary" @click="buscarOtroCodigo">
          <QrCode :size="15" /> Escanear o escribir el código nuevo
        </button>
        <router-link :to="BANDEJA" class="btn btn-ghost">Ir a la bandeja</router-link>
      </div>
    </BaseCard>

    <!-- Sin QR (o con un código que no se encontró, o con un envío que Trámite entregó): se
         escanea el QR o se escribe el código que muestra Trámite. -->
    <BaseCard v-else-if="pideCodigo || (codigo && !envios.length)" title="Buscar la entrega">
      <p v-if="error" class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> {{ error }}
      </p>
      <p v-if="avisoCodigo" class="aviso info guia">{{ avisoCodigo }}</p>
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
          avisoLleva ||
          (token || pedidos.length || envioUnico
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
            >Trámite y Archivo no registró la entrega de este envío, así que no tiene código. Indica
            por qué lo recibes; quedará en el historial.</label
          >
          <textarea
            id="motivo-sin-codigo"
            v-model="motivo"
            class="motivo"
            rows="2"
            :maxlength="MOTIVO_MAXIMO"
            placeholder="Ej.: Trámite lo dejó sin registrar la entrega"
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
