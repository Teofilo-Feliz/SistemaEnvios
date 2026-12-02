<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRouter } from "vue-router";
import {
  ClipboardCheck,
  Eye,
  History,
  PackageCheck,
  QrCode,
  RefreshCw,
  UserRoundCheck,
} from "lucide-vue-next";
import { tramiteService } from "@/services/tramiteService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import EnvioTramiteTarjeta from "@/components/tramite/EnvioTramiteTarjeta.vue";
import EntregarEnNombreDialogo from "@/components/tramite/EntregarEnNombreDialogo.vue";
import PanelQrEntregaSede from "@/components/chofer/PanelQrEntregaSede.vue";

const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
// Sin tramite.traslado (p. ej. un superadministrador al que no se le dio) solo se consulta: el
// backend exige ese permiso para recoger y entregar. Con el permiso, Global opera como Trámite.
const soloConsulta = computed(() => !auth.can("tramite.traslado"));
// Volver a mostrar (o generar de nuevo) el código de una entrega por confirmar: quien entregó, el
// dueño del traslado y el superadministrador (política tramite.renovar = tramite.traslado o
// parametros.administrar). El superadministrador ve todos los lotes, para destrabar los ajenos.
const puedeRenovar = computed(
  () => auth.can("tramite.traslado") || auth.can("parametros.administrar"),
);
const cargando = ref(true);
const error = ref("");
const datos = ref(null);

// Por recoger: nada marcado de entrada. Llevo encima: todo marcado (se desmarca lo que no se
// entrega ahora), como la entrega en la sede del chofer.
const marcados = reactive(new Set());
const desmarcados = reactive(new Set());

const porRecoger = computed(() => datos.value?.porRecoger ?? []);
const llevoEncima = computed(() => datos.value?.llevoEncima ?? []);
const deCompaneros = computed(() => datos.value?.deCompaneros ?? []);
const porConfirmar = computed(() => datos.value?.porConfirmar ?? []);

const elegidosParaRecoger = computed(() => porRecoger.value.filter((x) => marcados.has(x.envioId)));
const elegidosParaEntregar = computed(() =>
  llevoEncima.value.filter((x) => !desmarcados.has(x.envioId)),
);

async function cargar() {
  error.value = "";
  try {
    const { data } = await tramiteService.obtenerPendientes();
    datos.value = data;
    // Lo marcado sobrevive a la recarga si el envío sigue ahí; lo que se fue, se olvida.
    const vigentes = new Set((data.porRecoger ?? []).map((x) => x.envioId));
    for (const id of [...marcados]) if (!vigentes.has(id)) marcados.delete(id);
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar los envíos.";
  } finally {
    cargando.value = false;
  }
}

function alternar(conjunto, id) {
  if (conjunto.has(id)) conjunto.delete(id);
  else conjunto.add(id);
}

function verificarYRecoger() {
  const ids = elegidosParaRecoger.value.map((x) => x.envioId);
  if (!ids.length) return;
  router.push({ name: "tramite-recoger", query: { envios: ids.join(",") } });
}

const entregando = ref(false);
async function entregarEnTecnologia() {
  const envios = elegidosParaEntregar.value;
  if (!envios.length) return;
  const ok = await confirmAction({
    title: "Entregué en Tecnología",
    html: `<p>¿Entregaste ${envios.length} envío(s) en Tecnología?</p><p><strong>${envios
      .map((x) => escapeHtml(x.numeroEnvio))
      .join(
        "<br>",
      )}</strong></p><p>Respondes por los equipos hasta que soporte técnico confirme la entrega con tu código.</p>`,
    confirmText: "Sí, los entregué",
  });
  if (!ok) return;
  entregando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    const { data } = await tramiteService.entregar(
      envios.map((x) => x.envioId),
      ubicacion,
    );
    ui.notify(`Entregado(s) en Tecnología: ${envios.length}. Tecnología fue avisada.`, "success");
    desmarcados.clear();
    mostrarPanel(data, { envioIds: envios.map((x) => x.envioId) });
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible registrar la entrega.", "error");
  } finally {
    entregando.value = false;
    await cargar();
  }
}

// Entregar lo que lleva un compañero: el diálogo pide el motivo y muestra ahí el error.
const enNombreDe = ref(null);
const enNombreEnviando = ref(false);
const enNombreError = ref("");
function abrirEnNombre(envio) {
  enNombreError.value = "";
  enNombreDe.value = envio;
}
async function entregarEnNombre(motivo) {
  const envio = enNombreDe.value;
  enNombreEnviando.value = true;
  enNombreError.value = "";
  try {
    const { data } = await tramiteService.entregarEnNombre(envio.envioId, motivo);
    ui.notify(`${envio.numeroEnvio} quedó entregado en Tecnología.`, "success");
    enNombreDe.value = null;
    mostrarPanel(data, { envioIds: [envio.envioId] });
    await cargar();
  } catch (e) {
    enNombreError.value = e.userMessage || "No fue posible registrar la entrega.";
  } finally {
    enNombreEnviando.value = false;
  }
}

// El QR y el código del lote: los escanea (o los escribe) soporte técnico con su propia sesión. La
// entrega solo cuenta cuando confirma; hasta entonces el lote sigue en "Por confirmar".
const panel = ref(null);
function mostrarPanel(
  entrega,
  { entregadoPor = "", envioIds = [], escaneadoPor = "", fechaEscaneo = "" } = {},
) {
  // Sin token no hay nada que escanear (respuesta inesperada): el aviso de éxito ya salió. Un
  // lote ya tomado se abre igual, para ver cómo va.
  if (!entrega?.token && !escaneadoPor) return;
  panel.value = {
    token: entrega.token ? String(entrega.token) : "",
    codigo: entrega.codigo ?? "",
    venceEn: entrega.venceEn ?? "",
    numerosEnvio: entrega.numerosEnvio ?? [],
    envioIds,
    escaneadoPor,
    fechaEscaneo,
    entregadoPor,
  };
}

// Lo que el panel consulta cada 5 s mientras está abierto: cómo va la entrega de ese lote.
async function estadoDelPanel(token) {
  const ids = panel.value?.envioIds ?? [];
  if (!ids.length) return null;
  const { data } = await tramiteService.estadoEntrega(ids, token);
  return data;
}

// "Generar otro código" con el lote tomado: el código nuevo deja fuera a quien lo escaneó. Sin
// token (el superadministrador ve los lotes ajenos sin él), por el envío.
async function liberarPanel() {
  const actual = panel.value;
  if (!actual || (!actual.token && !actual.envioIds.length)) return;
  try {
    const { data } = actual.token
      ? await tramiteService.renovarEntrega(actual.token, { liberar: true })
      : await tramiteService.renovarEntregaPorEnvio(actual.envioIds[0], { liberar: true });
    // Si mientras tanto se cerró, no se vuelve a abrir.
    if (panel.value === actual)
      mostrarPanel(
        { ...data, numerosEnvio: data.numerosEnvio ?? actual.numerosEnvio },
        { entregadoPor: actual.entregadoPor, envioIds: actual.envioIds },
      );
  } catch (e) {
    // 404: ya lo confirmaron. La lista recargada dice la verdad; no se deja el panel a medias.
    if (panel.value === actual) panel.value = null;
    ui.notify(e.userMessage || "No fue posible generar un código nuevo.", "error");
  } finally {
    await cargar();
  }
}

// El código del panel ya no es el del lote (otro generó uno nuevo o liberó la toma), o no hay
// ninguno a la vista. Se pide el vigente sin liberar, por el envío: el token del panel puede ser
// el viejo, y por envío se llega al lote tal como está ahora.
async function refrescarPanel() {
  const actual = panel.value;
  if (!actual?.envioIds.length) return;
  try {
    const { data } = await tramiteService.renovarEntregaPorEnvio(actual.envioIds[0]);
    if (panel.value === actual)
      mostrarPanel(
        { ...data, numerosEnvio: data.numerosEnvio ?? actual.numerosEnvio },
        { entregadoPor: actual.entregadoPor, envioIds: actual.envioIds },
      );
  } catch (e) {
    if (panel.value !== actual) return;
    if (e.response?.status === 409) {
      // Ya lo volvieron a tomar: se ve en Escaneado; el sondeo trae la hora.
      const nombre = /Ya lo está recibiendo (.+)\.$/.exec(e.userMessage ?? "")?.[1] ?? "";
      panel.value = { ...actual, token: "", codigo: "", escaneadoPor: nombre, fechaEscaneo: "" };
    } else {
      // 404: ya lo confirmaron (o no se puede): la lista recargada dice la verdad.
      panel.value = null;
      ui.notify(e.userMessage || "No fue posible mostrar el código.", "error");
    }
  } finally {
    await cargar();
  }
}

// Quien solo consulta (el superadministrador) muestra el código de una entrega ajena: responde
// quien entregó, no él.
const notaPanel = computed(() =>
  soloConsulta.value && panel.value?.entregadoPor
    ? `${panel.value.entregadoPor} sigue respondiendo por los equipos hasta que soporte técnico confirme.`
    : "Sigues respondiendo por los equipos hasta que soporte técnico confirme.",
);
const instruccionPanel = computed(() =>
  soloConsulta.value
    ? "Muéstrale este código a soporte técnico para que lo escanee con su celular, o díctaselo."
    : "Muéstrale este código a soporte técnico para que lo escanee con su celular. Si no puede escanear, díctale el código.",
);

/**
 * Clave estable de un lote: el token, o el envío si se entregó antes de que hubiera QR o si es un
 * lote ajeno que el superadministrador ve sin su código.
 */
function claveLote(lote) {
  return lote.token ?? `envio-${lote.envios[0]?.envioId}`;
}

// Volver a mostrar el código. Si sigue vigente el servidor devuelve el mismo; si venció (o el lote
// es de antes del QR y no tiene), genera otro. Si hay token se renueva por él; si no (lote de antes
// del QR, o ajeno: el servidor no le da el código al superadministrador en la lista), por su envío,
// que renueva el lote entero y deja registrado quién lo vio.
const renovando = ref(null);
async function mostrarCodigo(lote) {
  if (renovando.value || !puedeRenovar.value) return;
  const envioIds = lote.envios.map((x) => x.envioId);
  // Ya lo tomaron: renovar respondería 409 (o liberaría sin querer). Se abre en Escaneado y el
  // panel consulta cómo va.
  if (lote.escaneadoPor) {
    mostrarPanel(
      {
        token: lote.token,
        venceEn: lote.venceEn,
        numerosEnvio: lote.envios.map((x) => x.numeroEnvio),
      },
      {
        entregadoPor: lote.entregadoPor ?? "",
        envioIds,
        escaneadoPor: lote.escaneadoPor,
        fechaEscaneo: lote.fechaEscaneo ?? "",
      },
    );
    return;
  }
  renovando.value = claveLote(lote);
  try {
    const { data } = lote.token
      ? await tramiteService.renovarEntrega(lote.token)
      : await tramiteService.renovarEntregaPorEnvio(lote.envios[0].envioId);
    mostrarPanel(data, { entregadoPor: lote.entregadoPor ?? "", envioIds });
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible mostrar el código.", "error");
  } finally {
    renovando.value = null;
    // Un código nuevo cambia el estado del lote; si ya lo confirmaron, desaparece de la lista.
    await cargar();
  }
}

onMounted(cargar);
useRefrescoAlVolver(cargar);
</script>

<template>
  <section>
    <div v-if="cargando" class="chofer-vacio">Cargando…</div>
    <template v-else-if="error && !datos">
      <p class="chofer-aviso">{{ error }}</p>
      <button type="button" class="chofer-boton secundario" @click="cargar">Reintentar</button>
    </template>

    <!-- Teléfono: una columna, herramientas al final. PC: Transportación | camino a Tecnología,
         herramientas arriba (pantalla-tramite.css). -->
    <div v-else-if="datos" class="tramite-tablero">
      <div v-if="error || soloConsulta" class="tramite-avisos tramite-columna">
        <!-- Con mala señal la recarga puede fallar: se avisa sin borrar lo último que se vio. -->
        <p v-if="error" class="chofer-aviso">{{ error }}</p>
        <p v-if="soloConsulta" class="chofer-aviso">
          Solo consulta: recoger y entregar lo hace el personal de Trámite y Archivo.
          <template v-if="puedeRenovar">
            Sí puedes mostrar o generar de nuevo el código de una entrega por confirmar.
          </template>
        </p>
      </div>

      <div class="chofer-card zona-recoger">
        <h2>Por recoger en Transportación ({{ porRecoger.length }})</h2>
        <EnvioTramiteTarjeta
          v-for="envio in porRecoger"
          :key="envio.envioId"
          :envio="envio"
          :seleccionable="!soloConsulta"
          seccion="porRecoger"
          :marcado="marcados.has(envio.envioId)"
          @alternar="alternar(marcados, $event)"
        />
        <p v-if="!porRecoger.length" class="chofer-vacio">
          No hay envíos esperando en Transportación.
        </p>
        <button
          v-else-if="!soloConsulta"
          type="button"
          class="chofer-boton accion-tarjeta"
          :disabled="!elegidosParaRecoger.length"
          @click="verificarYRecoger"
        >
          <ClipboardCheck :size="20" /> Verificar y recoger ({{ elegidosParaRecoger.length }})
        </button>
      </div>

      <div class="zona-traslado tramite-columna">
        <div v-if="!soloConsulta" class="chofer-card">
          <h2>Llevo encima ({{ llevoEncima.length }})</h2>
          <EnvioTramiteTarjeta
            v-for="envio in llevoEncima"
            :key="envio.envioId"
            :envio="envio"
            seleccionable
            seccion="llevoEncima"
            :marcado="!desmarcados.has(envio.envioId)"
            @alternar="alternar(desmarcados, $event)"
          />
          <p v-if="!llevoEncima.length" class="chofer-vacio">No llevas envíos encima.</p>
          <button
            v-else
            type="button"
            class="chofer-boton accion-tarjeta"
            :disabled="entregando || !elegidosParaEntregar.length"
            @click="entregarEnTecnologia"
          >
            <PackageCheck :size="20" /> Entregué en Tecnología ({{ elegidosParaEntregar.length }})
          </button>
        </div>

        <div v-if="porConfirmar.length" class="chofer-card">
          <h2>Por confirmar en Tecnología ({{ porConfirmar.length }})</h2>
          <div v-for="lote in porConfirmar" :key="claveLote(lote)" class="lote">
            <p v-if="lote.entregadoPor" class="lote-quien">
              Entregó <strong>{{ lote.entregadoPor }}</strong>
            </p>
            <EnvioTramiteTarjeta
              v-for="envio in lote.envios"
              :key="envio.envioId"
              :envio="envio"
              seccion="porConfirmar"
            />
            <p v-if="lote.escaneadoPor" class="lote-tomado">
              Escaneado por <strong>{{ lote.escaneadoPor }}</strong>
            </p>
            <button
              v-if="puedeRenovar"
              type="button"
              class="chofer-boton secundario boton-codigo"
              :disabled="Boolean(renovando)"
              @click="mostrarCodigo(lote)"
            >
              <template v-if="lote.escaneadoPor"> <Eye :size="18" /> Ver estado </template>
              <template v-else>
                <QrCode :size="18" />
                {{ lote.tieneCodigo && lote.vencido ? "Generar código nuevo" : "Mostrar código" }}
              </template>
            </button>
          </div>
        </div>

        <div v-if="deCompaneros.length || soloConsulta" class="chofer-card">
          <h2>
            {{ soloConsulta ? "En traslado a Tecnología" : "De mis compañeros" }}
            ({{ deCompaneros.length }})
          </h2>
          <p v-if="!deCompaneros.length" class="chofer-vacio">
            Nadie lleva envíos en este momento.
          </p>
          <div v-for="envio in deCompaneros" :key="envio.envioId" class="companero">
            <EnvioTramiteTarjeta :envio="envio" seccion="deCompaneros" />
            <button
              v-if="!soloConsulta"
              type="button"
              class="chofer-boton secundario boton-en-nombre"
              @click="abrirEnNombre(envio)"
            >
              <UserRoundCheck :size="18" /> Entregar en nombre de…
            </button>
          </div>
        </div>
      </div>

      <div class="tramite-herramientas">
        <router-link v-if="!soloConsulta" to="/tramite/historial" class="chofer-boton secundario">
          <History :size="18" /> Mi historial
        </router-link>
        <button type="button" class="chofer-boton secundario" @click="cargar">
          <RefreshCw :size="18" /> Actualizar
        </button>
      </div>
    </div>

    <EntregarEnNombreDialogo
      :envio="enNombreDe"
      :enviando="enNombreEnviando"
      :error="enNombreError"
      @cerrar="enNombreDe = null"
      @confirmar="entregarEnNombre"
    />

    <PanelQrEntregaSede
      :abierto="Boolean(panel)"
      :token="panel?.token ?? ''"
      :codigo="panel?.codigo ?? ''"
      :vence-en="panel?.venceEn ?? ''"
      :numeros-envio="panel?.numerosEnvio ?? []"
      url-base="/tecnologia/recibir-tramite"
      titulo="Entrega en Tecnología"
      :instruccion="instruccionPanel"
      texto-qr="QR para que soporte técnico confirme la entrega"
      :nota="notaPanel"
      :escaneado-por="panel?.escaneadoPor ?? ''"
      :fecha-escaneo="panel?.fechaEscaneo ?? ''"
      :consultar-estado="estadoDelPanel"
      :puede-liberar="puedeRenovar"
      @liberar="liberarPanel"
      @refrescar="refrescarPanel"
      @confirmado="cargar"
      @cerrar="panel = null"
    />
  </section>
</template>

<style scoped>
.companero,
.lote {
  padding-bottom: 10px;
  border-top: 1px solid var(--border);
}
.companero:first-of-type,
.lote:first-of-type {
  border-top: 0;
}
.companero :deep(.chofer-fila),
.lote :deep(.chofer-fila:first-child) {
  border-top: 0;
}
/* De quién es cada entrega por confirmar (el superadministrador las ve todas). */
.lote-quien {
  margin: 10px 0 0;
  color: var(--muted);
  font-size: 14px;
  overflow-wrap: anywhere;
}
.lote-quien strong {
  color: var(--ink);
}
/* Soporte técnico ya lo escaneó: en lugar del código se dice quién lo está recibiendo. */
.lote-tomado {
  margin: 8px 0 0;
  font-size: 15px;
  overflow-wrap: anywhere;
}
.accion-tarjeta {
  margin-top: 10px;
}
.boton-en-nombre,
.boton-codigo {
  min-height: 44px;
  font-size: 15px;
}
</style>
