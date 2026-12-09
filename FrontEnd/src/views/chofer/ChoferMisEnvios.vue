<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRouter } from "vue-router";
import { AlertTriangle, Eye, History, PackageCheck, QrCode, RefreshCw } from "lucide-vue-next";
import { choferService } from "@/services/choferService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { useUiStore } from "@/stores/uiStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { cuandoRD } from "@/utils/fechas";
import StatusBadge from "@/components/common/StatusBadge.vue";
import EscanerQr from "@/components/chofer/EscanerQr.vue";
import PanelQrEntregaSede from "@/components/chofer/PanelQrEntregaSede.vue";
import { RUTA_RECIBIR_CHOFER_FILIAL } from "@/config/vistasTecnologia";

const PENDIENTE_SEDE = "PENDIENTE_RECEPCION_TRANSPORTACION";
const PENDIENTE_FILIAL = "PENDIENTE_RECEPCION_FILIAL";
// Lo que ya dejó y espera que quien recibe lo confirme: Transportación en la sede o la filial.
const POR_CONFIRMAR_EN_DESTINO = [PENDIENTE_SEDE, PENDIENTE_FILIAL];
const CLAVE_SEDE = "TRANSPORTACION";

const router = useRouter();
const ui = useUiStore();
const cargando = ref(true);
const error = ref("");
const datos = ref(null);
const escaneando = ref(false);

// Quien entregó declaró que el chofer se llevó estos envíos sin confirmar: debe reconocerlos.
const porReconocer = computed(() => {
  const ids = new Set(datos.value?.custodiaDeclaradaPorReconocer ?? []);
  return (datos.value?.grupos ?? []).flatMap((g) => g.envios).filter((x) => ids.has(x.envioId));
});
const reconociendo = ref(0);
async function reconocer(envio) {
  reconociendo.value = envio.envioId;
  try {
    await choferService.reconocerRetiro(envio.envioId);
    ui.notify(`Listo: quedó constancia de que tienes ${envio.numeroEnvio}.`, "success");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible registrar tu confirmación.", "error");
  } finally {
    reconociendo.value = 0;
    await cargar({ fresca: true });
  }
}

// Las que el chofer ya abrió y no confirmó: es justo el caso que el sistema vigila.
const escaneadasSinConfirmar = computed(
  () => datos.value?.porConfirmar.filter((x) => x.fechaPrimerEscaneo).length ?? 0,
);

// Al volver a la pestaña lo piden a la vez el refresco al volver y la consulta periódica: una
// carga en curso se comparte en vez de repetirse. Tras una acción del chofer hace falta una
// respuesta posterior a ella (`fresca`): se espera la que está en curso y se pide otra.
let cargaEnCurso = null;
async function cargar({ fresca = false } = {}) {
  if (fresca && cargaEnCurso) await cargaEnCurso;
  cargaEnCurso ??= cargarAhora().finally(() => (cargaEnCurso = null));
  return cargaEnCurso;
}

// Cada acción sobre el panel (entregar en la sede, renovar el código) sube la versión. Una carga
// que empezó antes de la última acción trae la lista de antes: no se aplica ni decide sobre el
// panel (lo cerraría o volvería al QR viejo). La carga fresca que sigue a la acción sí cuenta.
let versionPanel = 0;
const marcarAccionPanel = () => versionPanel++;

async function cargarAhora() {
  const version = versionPanel;
  error.value = "";
  try {
    const { data } = await choferService.misEnvios();
    if (version !== versionPanel) return;
    datos.value = data;
    ahora.value = Date.now();
    revisarPanel();
    // Mientras Transportación o la filial no confirmen se mira cada tanto (el intervalo de
    // Configuración); sin pendientes, no hace falta.
    if (lotesPorConfirmar.value.length) sondeo.reanudar();
    else sondeo.detener();
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar tus envíos.";
  } finally {
    cargando.value = false;
  }
}

// --- Entregas en la sede o en una filial que quien recibe aún no confirma ----------------------

const ahora = ref(Date.now());
const todosLosEnvios = computed(() => (datos.value?.grupos ?? []).flatMap((g) => g.envios));

// Un lote por token: lo que el chofer entregó junto comparte QR y código. En la filial, lo que
// marcó antes de que hubiera códigos no tiene token: cada envío va solo, hasta "Mostrar código".
const lotesPorConfirmar = computed(() => {
  const lotes = new Map();
  for (const envio of todosLosEnvios.value) {
    if (!POR_CONFIRMAR_EN_DESTINO.includes(envio.estadoCodigo)) continue;
    const clave = envio.tokenEntregaSede || `sin-token-${envio.envioId}`;
    if (!lotes.has(clave))
      lotes.set(clave, {
        clave,
        enFilial: envio.estadoCodigo === PENDIENTE_FILIAL,
        destino: envio.destino,
        token: envio.tokenEntregaSede || "",
        codigo: envio.codigoEntregaSede || "",
        venceEn: envio.venceEntregaSede || "",
        // Quien recibe ya lo escaneó (lo tomó): el servidor no manda el código; se ve quién.
        escaneadoPor: envio.escaneadoSedePor || "",
        fechaEscaneo: envio.fechaEscaneoSede || "",
        envios: [],
      });
    lotes.get(clave).envios.push(envio);
  }
  return [...lotes.values()];
});
const lotesEnSede = computed(() => lotesPorConfirmar.value.filter((x) => !x.enFilial));
const lotesEnFilial = computed(() => lotesPorConfirmar.value.filter((x) => x.enFilial));
const enDosGrupos = (c) => (c?.length === 6 ? `${c.slice(0, 3)} ${c.slice(3)}` : c);
const vencido = (lote) => Boolean(lote.venceEn) && new Date(lote.venceEn).getTime() <= ahora.value;
// Quién confirma, para los textos: "Transportación" o la filial de destino.
const quienConfirma = (lote) => (lote?.enFilial ? lote.destino || "la filial" : "Transportación");

// Lo que ya dejó (sede o filial) ya no se entrega: se muestra aparte y sale de "A tu cargo".
const gruposACargo = computed(() =>
  (datos.value?.grupos ?? [])
    .map((g) => ({
      ...g,
      envios: g.envios.filter((x) => !POR_CONFIRMAR_EN_DESTINO.includes(x.estadoCodigo)),
    }))
    .filter((g) => g.envios.length),
);

// El panel muestra siempre un lote concreto. Nunca debe quedar abierto con un QR que ya no sirve.
const panel = ref(null);
const panelAbierto = ref(false);
// El panel ya mostró que quien recibe confirmó: queda abierto con ese aviso hasta "Listo",
// aunque la lista recargada ya no tenga el lote.
const panelConfirmado = ref(false);
function abrirPanel(lote) {
  panel.value = {
    // Las respuestas del servidor no dicen si es la sede o una filial: quien llama lo pasa.
    enFilial: Boolean(lote.enFilial),
    destino: lote.destino ?? "",
    token: lote.token,
    codigo: lote.codigo ?? "",
    venceEn: lote.venceEn ?? "",
    // Las respuestas del servidor (entregar, renovar) no traen "envios": quien llama pasa los ids.
    numerosEnvio: lote.numerosEnvio ?? (lote.envios ?? []).map((x) => x.numeroEnvio),
    envioIds: lote.envioIds ?? (lote.envios ?? []).map((x) => x.envioId),
    escaneadoPor: lote.escaneadoPor ?? "",
    fechaEscaneo: lote.fechaEscaneo ?? "",
  };
  panelAbierto.value = true;
}
// El mismo panel que en la sede, con los textos de la filial y su pantalla de recibir en el QR.
const textosPanelFilial = computed(() => {
  const filial = panel.value?.destino || "la filial";
  return {
    urlBase: RUTA_RECIBIR_CHOFER_FILIAL,
    titulo: `Entrega en ${filial}`,
    instruccion: "Muéstrale este código a quien recibe en la filial para que confirme la entrega.",
    textoQr: "QR para que la filial confirme la entrega",
    nota: "Sigues respondiendo por los equipos hasta que la filial confirme.",
  };
});
function cerrarPanel() {
  panelAbierto.value = false;
  panelConfirmado.value = false;
}

// Lo que el panel consulta cada 5 s mientras está abierto: cómo va la entrega de ese lote.
async function estadoDelPanel(token) {
  const ids = panel.value?.envioIds ?? [];
  if (!ids.length) return null;
  const { data } = await choferService.estadoEntregaSede(ids, token);
  return data;
}

// El código del panel ya no es el del lote (o no hay ninguno a la vista): la lista fresca lo trae,
// y revisarPanel vuelve a abrir el panel con el vigente.
function refrescarPanel() {
  cargar({ fresca: true });
}

function alConfirmar() {
  panelConfirmado.value = true;
  cargar({ fresca: true });
}

// "Generar otro código" con el lote tomado: el código nuevo deja fuera a quien lo escaneó.
async function liberarPanel() {
  const actual = panel.value;
  if (!actual?.token) return;
  marcarAccionPanel();
  try {
    const { data } = await choferService.renovarEntregaSede(actual.token, { liberar: true });
    marcarAccionPanel();
    abrirPanel({
      ...data,
      enFilial: actual.enFilial,
      destino: actual.destino,
      numerosEnvio: actual.numerosEnvio,
      envioIds: actual.envioIds,
      escaneadoPor: "",
      fechaEscaneo: "",
    });
  } catch (e) {
    marcarAccionPanel();
    // 404: ya lo confirmaron. Como al mostrar el código: se cierra y la lista dice la verdad.
    panelAbierto.value = false;
    ui.notify(e.userMessage || "No fue posible generar un código nuevo.", "error");
  } finally {
    await cargar({ fresca: true });
  }
}

// Tras cada carga: si el lote del panel ya no está pendiente con ese token, el QR dejó de servir.
function revisarPanel() {
  if (!panelAbierto.value || !panel.value || panelConfirmado.value) return;
  const numeros = new Set(panel.value.numerosEnvio);
  const conToken = lotesPorConfirmar.value.filter((l) => l.token);
  const mismoLote = conToken.find((l) => l.token === panel.value.token);
  if (mismoLote) {
    // Mismo token: se actualiza por si el servidor trae otra hora de vencimiento.
    abrirPanel(mismoLote);
    return;
  }
  // Se renovó desde otro lugar: se muestra el código nuevo del mismo lote.
  const renovado = conToken.find((l) => l.envios.some((x) => numeros.has(x.numeroEnvio)));
  if (renovado) {
    abrirPanel(renovado);
    return;
  }
  panelAbierto.value = false;
  // Si ninguno sigue en la lista, quien recibe ya los recibió.
  if (!todosLosEnvios.value.some((x) => numeros.has(x.numeroEnvio)))
    ui.notify(`${quienConfirma(panel.value)} confirmó la entrega.`, "success");
}

const renovando = ref("");
async function mostrarCodigo(lote) {
  // Lo marcó en la filial antes de que hubiera códigos: se le genera ahora, sin otro aviso a la filial.
  if (!lote.token) return generarCodigoFilial(lote);
  // Se decide con la hora del momento: el código pudo vencer desde la última carga.
  ahora.value = Date.now();
  // Ya lo tomaron: renovar respondería 409 (o liberaría sin querer). Se abre en Escaneado y el
  // panel consulta cómo va.
  if (lote.escaneadoPor || !vencido(lote)) return abrirPanel(lote);
  renovando.value = lote.token;
  marcarAccionPanel();
  try {
    const { data } = await choferService.renovarEntregaSede(lote.token);
    marcarAccionPanel();
    abrirPanel({
      ...data,
      enFilial: lote.enFilial,
      destino: lote.destino,
      numerosEnvio: lote.envios.map((x) => x.numeroEnvio),
      envioIds: lote.envios.map((x) => x.envioId),
    });
  } catch (e) {
    marcarAccionPanel();
    // 404: ya lo confirmaron (o no es suyo); 409: otro intento lo renovó a la vez. En ambos casos
    // la lista dice la verdad: se recarga y no se deja abierto un QR viejo.
    panelAbierto.value = false;
    ui.notify(e.userMessage || "No fue posible generar un código nuevo.", "error");
  } finally {
    renovando.value = "";
    await cargar({ fresca: true });
  }
}

/** "Mostrar código" de lo marcado en la filial sin código: el servidor solo le genera el código. */
async function generarCodigoFilial(lote) {
  renovando.value = lote.clave;
  marcarAccionPanel();
  try {
    const envioIds = lote.envios.map((x) => x.envioId);
    const { data } = await choferService.entregarEnFilial({ envioIds });
    marcarAccionPanel();
    abrirPanel({ ...data, enFilial: true, destino: lote.destino, envios: [], envioIds });
  } catch (e) {
    marcarAccionPanel();
    panelAbierto.value = false;
    ui.notify(e.userMessage || "No fue posible generar el código.", "error");
  } finally {
    renovando.value = "";
    await cargar({ fresca: true });
  }
}

const sondeo = useConsultaPeriodica(cargar);

const hora = (fecha) =>
  fecha ? new Date(fecha).toLocaleTimeString("es-DO", { hour: "2-digit", minute: "2-digit" }) : "";

// Entrega por lote (en la sede o en una filial): todos marcados por defecto; el chofer desmarca lo
// que no entrega ahora.
const desmarcados = reactive(new Set());
const entregando = ref(false);
function alternar(id) {
  if (desmarcados.has(id)) desmarcados.delete(id);
  else desmarcados.add(id);
}
const entregable = (envio) => envio.estadoCodigo === "EN_TRANSITO";
const marcadosDe = (grupo) =>
  grupo.envios.filter((x) => entregable(x) && !desmarcados.has(x.envioId));
const esSede = (grupo) => grupo.clave === CLAVE_SEDE;

// En la filial, lo de esa filial (cada grupo es una sola filial). La confirmación la nombra para
// que no se marque en otra. Como en la sede: la filial confirma con el QR o el código del chofer.
async function entregarEnFilial(grupo) {
  const envios = marcadosDe(grupo);
  const ok = await confirmAction({
    title: "Entregar en la filial",
    html: `<p>¿Entregaste en <strong>${escapeHtml(grupo.destino)}</strong> estos ${envios.length} envío(s)?</p><p><strong>${envios
      .map((x) => escapeHtml(x.numeroEnvio))
      .join(
        "<br>",
      )}</strong></p><p>Te mostraremos un código para la filial. Sigues respondiendo por ellos hasta que la filial lo confirme.</p>`,
    confirmText: "Sí, los entregué",
  });
  if (!ok) return;
  entregando.value = true;
  marcarAccionPanel();
  try {
    const ubicacion = await obtenerUbicacion();
    const envioIds = envios.map((x) => x.envioId);
    const { data } = await choferService.entregarEnFilial({
      envioIds,
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    // Lo que se cargó mientras se enviaba es de antes de la entrega: no cuenta.
    marcarAccionPanel();
    desmarcados.clear();
    abrirPanel({ ...data, enFilial: true, destino: grupo.destino, envios: [], envioIds });
    await cargar({ fresca: true });
  } catch (e) {
    marcarAccionPanel();
    ui.notify(e.userMessage || "No fue posible registrar la entrega.", "error");
    await cargar({ fresca: true });
  } finally {
    entregando.value = false;
  }
}

async function entregarEnSede(grupo) {
  const envios = marcadosDe(grupo);
  const ok = await confirmAction({
    title: "Entregar en la sede",
    html: `<p>¿Entregaste en Transportación (sede) estos ${envios.length} envío(s)?</p><p><strong>${envios
      .map((x) => escapeHtml(x.numeroEnvio))
      .join(
        "<br>",
      )}</strong></p><p>Te mostraremos un código para Transportación. Sigues respondiendo por ellos hasta que lo confirmen.</p>`,
    confirmText: "Sí, los entregué",
  });
  if (!ok) return;
  entregando.value = true;
  marcarAccionPanel();
  try {
    const ubicacion = await obtenerUbicacion();
    const { data } = await choferService.entregarEnTransportacion({
      envioIds: envios.map((x) => x.envioId),
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    // Lo que se cargó mientras se enviaba es de antes de la entrega: no cuenta.
    marcarAccionPanel();
    desmarcados.clear();
    // Antes de recargar: la carga revisa el panel abierto contra la lista nueva.
    abrirPanel({ ...data, envios: [], envioIds: envios.map((x) => x.envioId) });
    await cargar({ fresca: true });
  } catch (e) {
    marcarAccionPanel();
    ui.notify(e.userMessage || "No fue posible registrar la entrega.", "error");
    await cargar({ fresca: true });
  } finally {
    entregando.value = false;
  }
}

onMounted(cargar);
useRefrescoAlVolver(cargar);
</script>

<template>
  <section>
    <div v-if="cargando" class="chofer-vacio">Cargando tus envíos…</div>
    <template v-else-if="error && !datos">
      <p class="chofer-aviso">{{ error }}</p>
      <button type="button" class="chofer-boton secundario" @click="cargar">Reintentar</button>
    </template>

    <template v-else-if="datos && !datos.vinculado">
      <div class="chofer-card">
        <h2>Tu usuario aún no está vinculado a un chofer</h2>
        <p>
          Pide a Transportación que te vincule en el catálogo de choferes. Cuando lo hagan, aquí
          verás tus envíos.
        </p>
      </div>
    </template>

    <template v-else-if="datos">
      <!-- Con mala señal la recarga puede fallar: se avisa sin borrar lo último que se vio. -->
      <p v-if="error" class="chofer-aviso">
        {{ error }}
        <button type="button" class="chofer-boton secundario" @click="cargar">Reintentar</button>
      </p>
      <p v-if="escaneadasSinConfirmar" class="chofer-aviso">
        Tienes {{ escaneadasSinConfirmar }} entrega(s) escaneada(s) sin confirmar. Confírmalas o
        recházalas.
      </p>

      <div v-for="envio in porReconocer" :key="`r-${envio.envioId}`" class="chofer-aviso">
        <p style="margin: 0 0 8px">
          Quien te entregó declaró que retiraste <strong>{{ envio.numeroEnvio }}</strong> sin
          confirmar. Confirma que lo tienes; si te falta algo, avisa a Transportación.
        </p>
        <button
          type="button"
          class="chofer-boton accion"
          :disabled="reconociendo === envio.envioId"
          @click="reconocer(envio)"
        >
          <PackageCheck :size="20" /> Lo tengo
        </button>
      </div>

      <button type="button" class="chofer-boton" @click="escaneando = true">
        <QrCode :size="22" /> Escanear QR
      </button>

      <div v-if="datos.porConfirmar.length" class="chofer-card" style="margin-top: 12px">
        <h2>Por confirmar</h2>
        <div v-for="item in datos.porConfirmar" :key="item.tokenQr" class="chofer-fila">
          <div class="detalle">
            <strong>{{ item.numeroEnvio }}</strong>
            <small>{{ item.origen }} · {{ item.cantidadEquipos }} equipo(s)</small>
            <small v-if="item.fechaPrimerEscaneo"
              >Escaneado a las {{ hora(item.fechaPrimerEscaneo) }}</small
            >
          </div>
          <button
            type="button"
            class="chofer-boton secundario"
            style="width: auto; padding: 0 14px"
            @click="
              router.push({ path: `/chofer/entrega/${item.tokenQr}`, query: { desde: 'lista' } })
            "
          >
            Verificar
          </button>
        </div>
      </div>

      <!-- Ya los dejó en la sede: siguen siendo suyos hasta que Transportación confirme. -->
      <div v-if="lotesEnSede.length" class="chofer-card" style="margin-top: 12px">
        <h2>Esperando que Transportación confirme</h2>
        <div v-for="lote in lotesEnSede" :key="lote.clave" class="lote-sede">
          <div v-for="envio in lote.envios" :key="envio.envioId" class="chofer-fila">
            <div class="detalle">
              <strong>{{ envio.numeroEnvio }}</strong>
              <small>Desde {{ envio.origen }} · {{ envio.cantidadEquipos }} equipo(s)</small>
            </div>
            <StatusBadge :status="envio.estadoCodigo" />
          </div>
          <template v-if="lote.token">
            <p v-if="lote.escaneadoPor" class="lote-vence">
              Escaneado por <strong>{{ lote.escaneadoPor }}</strong>
            </p>
            <p v-else-if="vencido(lote)" class="lote-vence espera">
              El código venció. Genera uno nuevo para que Transportación lo escanee.
            </p>
            <p v-else-if="lote.venceEn" class="lote-vence">
              Código {{ enDosGrupos(lote.codigo) }} · vence {{ cuandoRD(lote.venceEn) }}
            </p>
            <button
              type="button"
              class="chofer-boton"
              :class="{ secundario: lote.escaneadoPor || !vencido(lote) }"
              :disabled="renovando === lote.token"
              @click="mostrarCodigo(lote)"
            >
              <template v-if="lote.escaneadoPor"> <Eye :size="20" /> Ver estado </template>
              <template v-else-if="vencido(lote)">
                <RefreshCw :size="20" /> Generar código nuevo
              </template>
              <template v-else> <QrCode :size="20" /> Mostrar código </template>
            </button>
          </template>
        </div>
      </div>

      <!-- Ya los dejó en una filial: siguen siendo suyos hasta que la filial confirme. -->
      <div v-if="lotesEnFilial.length" class="chofer-card" style="margin-top: 12px">
        <h2>Esperando que la filial confirme</h2>
        <div v-for="lote in lotesEnFilial" :key="lote.clave" class="lote-sede">
          <p class="lote-destino">En {{ lote.destino }}</p>
          <div v-for="envio in lote.envios" :key="envio.envioId" class="chofer-fila">
            <div class="detalle">
              <strong>{{ envio.numeroEnvio }}</strong>
              <small>Desde {{ envio.origen }} · {{ envio.cantidadEquipos }} equipo(s)</small>
            </div>
            <StatusBadge :status="envio.estadoCodigo" />
          </div>
          <p v-if="!lote.token" class="lote-vence espera">
            La filial confirma con tu código. Genéralo y muéstraselo.
          </p>
          <p v-else-if="lote.escaneadoPor" class="lote-vence">
            Escaneado por <strong>{{ lote.escaneadoPor }}</strong>
          </p>
          <p v-else-if="vencido(lote)" class="lote-vence espera">
            El código venció. Genera uno nuevo para que la filial lo escanee.
          </p>
          <p v-else-if="lote.venceEn" class="lote-vence">
            Código {{ enDosGrupos(lote.codigo) }} · vence {{ cuandoRD(lote.venceEn) }}
          </p>
          <button
            type="button"
            class="chofer-boton"
            :class="{ secundario: lote.token && (lote.escaneadoPor || !vencido(lote)) }"
            :disabled="renovando === (lote.token || lote.clave)"
            @click="mostrarCodigo(lote)"
          >
            <template v-if="lote.escaneadoPor"> <Eye :size="20" /> Ver estado </template>
            <template v-else-if="lote.token && vencido(lote)">
              <RefreshCw :size="20" /> Generar código nuevo
            </template>
            <template v-else> <QrCode :size="20" /> Mostrar código </template>
          </button>
        </div>
      </div>

      <div
        v-for="grupo in gruposACargo"
        :key="grupo.clave"
        class="chofer-card"
        :style="{ marginTop: '12px' }"
      >
        <h2>A tu cargo · Entregar en {{ grupo.destino }} ({{ grupo.envios.length }})</h2>
        <component
          :is="grupo.permiteLote ? 'label' : 'div'"
          v-for="envio in grupo.envios"
          :key="envio.envioId"
          class="chofer-fila"
          :class="{ seleccionable: grupo.permiteLote }"
        >
          <input
            v-if="grupo.permiteLote && entregable(envio)"
            type="checkbox"
            class="marca"
            :checked="!desmarcados.has(envio.envioId)"
            @change="alternar(envio.envioId)"
          />
          <div class="detalle">
            <strong>{{ envio.numeroEnvio }}</strong>
            <small>Desde {{ envio.origen }} · {{ envio.cantidadEquipos }} equipo(s)</small>
            <small v-if="envio.estadoCodigo === 'INCIDENCIA_TRANSPORTACION'" class="espera">
              Reportaste un problema. Espera las instrucciones de Transportación.
            </small>
            <router-link
              v-if="envio.estadoCodigo === 'EN_TRANSITO'"
              class="reportar"
              :to="{
                path: `/chofer/envios/${envio.envioId}/problema`,
                query: { numero: envio.numeroEnvio },
              }"
              @click.stop
            >
              <AlertTriangle :size="14" /> Reportar problema
            </router-link>
          </div>
          <StatusBadge :status="envio.estadoCodigo" />
        </component>
        <!-- Cada grupo llega a un solo sitio (la sede, o una filial): se entrega de un toque, con
             un QR para todo el lote. -->
        <button
          v-if="grupo.permiteLote && grupo.envios.some(entregable)"
          type="button"
          class="chofer-boton accion"
          style="margin-top: 10px"
          :disabled="entregando || !marcadosDe(grupo).length"
          @click="esSede(grupo) ? entregarEnSede(grupo) : entregarEnFilial(grupo)"
        >
          <PackageCheck :size="20" />
          {{ esSede(grupo) ? "Entregué en la sede" : `Entregué en ${grupo.destino}` }}
          ({{ marcadosDe(grupo).length }})
        </button>
      </div>

      <!-- Transportación se los pasó a otro chofer: responde éste hasta que el nuevo confirme. -->
      <div v-if="datos.esperandoOtroChofer?.length" class="chofer-card" style="margin-top: 12px">
        <h2>Esperando al chofer nuevo ({{ datos.esperandoOtroChofer.length }})</h2>
        <div v-for="item in datos.esperandoOtroChofer" :key="item.envioId" class="chofer-fila">
          <div class="detalle">
            <strong>{{ item.numeroEnvio }}</strong>
            <small>Va a {{ item.destino }}</small>
            <small class="espera"
              >Esperando a {{ item.choferNuevo }}. Sigues respondiendo hasta que él confirme que
              recibió los equipos.</small
            >
          </div>
        </div>
      </div>

      <p
        v-if="
          !datos.porConfirmar.length &&
          !gruposACargo.length &&
          !lotesPorConfirmar.length &&
          !datos.esperandoOtroChofer?.length
        "
        class="chofer-vacio"
      >
        No tienes envíos a tu cargo.
      </p>

      <!-- Aquí solo lo vigente. Lo entregado, rechazado o reasignado está en el historial. -->
      <router-link to="/chofer/historial" class="chofer-boton secundario" style="margin-top: 12px">
        <History :size="18" /> Mi historial
      </router-link>

      <button
        type="button"
        class="chofer-boton secundario"
        style="margin-top: 12px"
        @click="cargar"
      >
        <RefreshCw :size="18" /> Actualizar
      </button>
    </template>

    <EscanerQr v-if="escaneando" @cerrar="escaneando = false" />
    <PanelQrEntregaSede
      :abierto="panelAbierto && Boolean(panel)"
      :token="panel?.token ?? ''"
      :codigo="panel?.codigo ?? ''"
      :vence-en="panel?.venceEn ?? ''"
      :numeros-envio="panel?.numerosEnvio ?? []"
      :escaneado-por="panel?.escaneadoPor ?? ''"
      :fecha-escaneo="panel?.fechaEscaneo ?? ''"
      v-bind="panel?.enFilial ? textosPanelFilial : {}"
      :consultar-estado="estadoDelPanel"
      @liberar="liberarPanel"
      @confirmado="alConfirmar"
      @refrescar="refrescarPanel"
      @cerrar="cerrarPanel"
    />
  </section>
</template>

<style scoped>
/* A qué filial corresponde el código de ese lote. */
.lote-destino {
  margin: 0 0 4px;
  font-weight: 600;
  overflow-wrap: anywhere;
}
.seleccionable {
  cursor: pointer;
}
/* Un número, origen o destino largos se parten en vez de empujar la fila fuera de la pantalla. */
.detalle,
.chofer-card h2 {
  overflow-wrap: anywhere;
}
.marca {
  width: 24px;
  height: 24px;
  flex: none;
}
.reportar {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  margin-top: 6px;
  color: #b4232a;
  font-size: 14px;
  font-weight: 600;
}
.espera {
  color: #9a5b00;
  font-weight: 600;
}
/* Cada lote entregado junto en la sede: sus envíos y el botón de su código. */
.lote-sede + .lote-sede {
  margin-top: 12px;
  padding-top: 12px;
  border-top: 1px solid var(--border);
}
.lote-vence {
  margin: 6px 0 10px;
  font-size: 16px;
}
</style>
