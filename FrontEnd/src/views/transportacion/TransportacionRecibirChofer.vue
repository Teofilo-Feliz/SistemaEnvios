<script setup>
/**
 * "Recibir del chofer": Transportación confirma, equipo por equipo, lo que el chofer dice haber
 * dejado en la sede. Recién al confirmar el envío pasa a Recibido por Transportación, el chofer
 * deja de responder por él y Trámite y Archivo recibe el aviso para recogerlo.
 *
 * Se llega de tres formas, y cada una es una vía distinta para el backend:
 *  - ?token=…              el QR del teléfono del chofer (vía Qr). Si venció, se recibe desde la bandeja.
 *  - ?envios=1,2           la bandeja "Por confirmar en la sede" (vía Bandeja).
 *  - ?envios=1&respaldo=1  En ruta: el chofer no pudo marcar la entrega (vía EnNombreDelChofer,
 *                          con motivo).
 *
 * Lo normal es que todo llegue bien, así que cada equipo empieza en "Recibido" y solo se tocan
 * las excepciones. La confirmación es todo o nada sobre lo que se incluye.
 *
 * El QR es de un solo uso: abrirlo (o escribir su código) lo toma para quien lo abre. Si ya lo
 * tomó otra persona, el servidor responde 409 "Ya lo está recibiendo {nombre}." y la pantalla
 * solo muestra ese mensaje con "Volver"; igual con un 403 (sin permiso o su propia entrega).
 * Desde la bandeja un lote tomado solo se avisa: quien lo tomó puede terminar aquí.
 *
 * Si el chofer marcó un envío que no llegó (lo dejó en el camión), "No llegó, dejar pendiente" lo
 * saca de esta recepción: sigue por confirmar, a cargo del chofer, con su alerta corriendo, y se
 * recibe después desde la bandeja. Marcarlo "Falta" lo cerraría con faltantes contra el chofer
 * aunque los equipos sigan con él. Tiene que quedar al menos un envío incluido.
 */
import { computed, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { AlertTriangle, ArrowLeft, CheckCircle2, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EquipoVerificacionFila from "@/components/tramite/EquipoVerificacionFila.vue";
import { recepcionSedeService, VIAS_RECEPCION_SEDE } from "@/services/recepcionSedeService";
import { RESULTADOS_EQUIPO } from "@/services/tramiteService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { fechaHora, haceCuanto } from "@/utils/fechas";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { MAX_CARACTERES_MOTIVO, useReglasStore } from "@/stores/reglasStore";
import "@/assets/styles/verificacion-columnas.css";

const BANDEJA = "/transportacion/recepcion-chofer";
// El mínimo de motivos y comentarios lo fija el superadministrador (Configuración › Límites de
// operación); el máximo es el largo de la columna.
const reglas = useReglasStore().reglas;
const MOTIVO_MAXIMO = MAX_CARACTERES_MOTIVO;

const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
// El QR o el código abren esta pantalla con cualquier sesión (el servidor registra el intento y
// responde 403): sin el permiso no se ofrece la bandeja, a la que no podría entrar.
const puedeRecibir = computed(() => auth.can("transportes.confirmar"));

const token = computed(() => String(route.query.token ?? "").trim());
const respaldo = computed(() => route.query.respaldo === "1" || route.query.respaldo === "true");
const pedidos = computed(() =>
  String(route.query.envios ?? "")
    .split(",")
    .map((x) => Number.parseInt(x, 10))
    .filter((x) => Number.isInteger(x) && x > 0),
);
const via = computed(() => {
  if (token.value) return VIAS_RECEPCION_SEDE.qr;
  return respaldo.value ? VIAS_RECEPCION_SEDE.enNombreDelChofer : VIAS_RECEPCION_SEDE.bandeja;
});
const enNombreDelChofer = computed(() => via.value === VIAS_RECEPCION_SEDE.enNombreDelChofer);

const cargando = ref(true);
const enviando = ref(false);
const error = ref("");
const fallaCarga = ref(false);
const vencido = ref(false);
// QR de un solo uso: el lote lo tomó otra persona (409 "Ya lo está recibiendo {nombre}.") o este
// usuario no puede recibirlo (403: sin permiso o su propia entrega). Es el mensaje del servidor,
// tal cual; no se ofrece otra vía ni motivo, solo volver. Vacío si no aplica.
const bloqueo = ref("");
// Entrando desde la bandeja: quién escaneó ya el QR de ese lote (informativo). Vacío si nadie.
const tomadoPor = ref("");
// Cada envío lleva el chofer que lo trae y cuándo dijo haberlo dejado (si ya lo dijo).
const envios = ref([]);
const motivo = ref("");
const motivoTocado = ref(false);
// Lo verificado, por equipo: { resultado, comentario }. Vive fuera de la lista para que una
// recarga (409, 400) no borre lo que ya se marcó.
const verificacion = reactive({});
// Los envíos que Transportación deja fuera porque no llegaron, por envioId. También sobreviven a
// una recarga; se limpian al abrir otra entrega.
const dejados = reactive({});

const estado = (equipo) => verificacion[equipo.envioEquipoId];
// Dejar uno pendiente solo tiene sentido cuando el chofer marcó la entrega (QR o bandeja) y hay
// más de un envío: con uno solo, lo que corresponde es no confirmar.
const puedeDejar = computed(() => !enNombreDelChofer.value && envios.value.length > 1);
const dejado = (envio) => puedeDejar.value && Boolean(dejados[envio.envioId]);
const incluidos = computed(() => envios.value.filter((x) => !dejado(x)));
const pendientesDejados = computed(() => envios.value.filter((x) => dejado(x)));
const equipos = computed(() => incluidos.value.flatMap((x) => x.equipos ?? []));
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
    !enNombreDelChofer.value ||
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
const textoBoton = computed(() =>
  incluidos.value.length === 1
    ? "Confirmar recepción (1 envío)"
    : `Confirmar recepción (${incluidos.value.length} envíos)`,
);
const textoResultado = (valor) => RESULTADOS_EQUIPO.find((x) => x.valor === valor)?.texto ?? valor;

// La URL la cambia la pantalla al quitar lo que ya no está pendiente; eso no pide recargar.
let urlPropia = false;

/** Deja en la URL solo los envíos que siguen pendientes, sin perder respaldo=1. */
function ajustarUrl(ids) {
  // Si no queda ninguno la URL no se toca: así el aviso dice que ya no esperan, no que no se eligió nada.
  if (token.value || !ids.length || ids.length === pedidos.value.length) return;
  const query = ids.length ? { envios: ids.join(",") } : {};
  if (ids.length && respaldo.value) query.respaldo = "1";
  urlPropia = true;
  router.replace({ query });
}

async function traer() {
  if (token.value) {
    const { data } = await recepcionSedeService.loteToken(token.value);
    vencido.value = Boolean(data.vencido);
    if (vencido.value) return [];
    return (data.envios ?? []).map((x) => ({ ...x, chofer: data.chofer }));
  }
  if (!pedidos.value.length) return [];
  const { data } = await recepcionSedeService.pendientes();
  // Desde la bandeja: si alguien ya escaneó el QR de ese lote solo se avisa. Quien lo tomó puede
  // terminar aquí y la pantalla no sabe si es él; a cualquier otro el servidor le responde 409.
  tomadoPor.value = respaldo.value
    ? ""
    : [
        ...new Set(
          (data.porConfirmar ?? [])
            .filter(
              (lote) =>
                lote.escaneadoPor &&
                (lote.envios ?? []).some((x) => pedidos.value.includes(x.envioId)),
            )
            .map((lote) => lote.escaneadoPor),
        ),
      ].join(", ");
  const quedan = respaldo.value
    ? (data.enTransito ?? []).filter((x) => pedidos.value.includes(x.envioId))
    : (data.porConfirmar ?? []).flatMap((lote) =>
        (lote.envios ?? [])
          .filter((x) => pedidos.value.includes(x.envioId))
          .map((x) => ({ ...x, chofer: lote.chofer })),
      );
  ajustarUrl(quedan.map((x) => x.envioId));
  return quedan;
}

/**
 * conservarError: la recarga tras un envío fallido no tapa el mensaje del servidor ("ya lo confirmó
 * {nombre}"). Si además falla (p. ej. 404: el otro usuario confirmó el lote y el QR ya no existe), se
 * sigue viendo ese mensaje con el camino de vuelta a la bandeja.
 * status: el del Recibir fallido. Solo un 409 "Ya lo está recibiendo…" bloquea la pantalla; otro
 * rechazo (un 400, o un 409 por otra causa) no le quita a quien tomó el lote lo que ya marcó.
 */
async function cargar({ conservarError = false, status = 0 } = {}) {
  fallaCarga.value = false;
  vencido.value = false;
  bloqueo.value = "";
  tomadoPor.value = "";
  cargando.value = !envios.value.length;
  try {
    const quedan = await traer();
    // Desde la bandeja, el servidor rechazó el Recibir (409) y el lote sigue tomado: lo está
    // recibiendo otra persona. Su mensaje, tal cual, con "Volver", como al abrir el QR.
    if (
      conservarError &&
      status === 409 &&
      error.value.startsWith("Ya lo está recibiendo") &&
      tomadoPor.value
    ) {
      bloqueo.value = error.value;
      error.value = "";
      envios.value = [];
      return;
    }
    // Todo empieza en "Recibido": lo normal es que llegue bien. Lo ya marcado se conserva.
    for (const equipo of quedan.flatMap((x) => x.equipos ?? []))
      verificacion[equipo.envioEquipoId] ??= { resultado: "Recibido", comentario: "" };
    envios.value = quedan;
  } catch (e) {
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
      error.value = e.userMessage || "No fue posible cargar la entrega del chofer.";
    // Un 404 o 409 del QR o de la lista es una respuesta (ya se confirmó, no existe): no se
    // ofrece reintentar. Sin respuesta, sí.
    fallaCarga.value = !e.response;
  } finally {
    cargando.value = false;
  }
}

function resumenHtml() {
  const partes = [
    `<p>Recibes ${incluidos.value.length} envío(s) con ${equipos.value.length} equipo(s)` +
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
      `<p>${excepciones.value.length} equipo(s) quedarán reportados con problema:</p>` +
        `<ul style="text-align:left;margin:0 0 12px;padding-left:20px">${items}</ul>`,
    );
  } else {
    partes.push("<p>Todos los equipos llegaron bien.</p>");
  }
  if (pendientesDejados.value.length)
    partes.push(
      `<p><strong>${escapeHtml(pendientesDejados.value.map((x) => x.numeroEnvio).join(", "))}</strong>: ` +
        (pendientesDejados.value.length === 1
          ? "no llegó; queda pendiente, a cargo del chofer.</p>"
          : "no llegaron; quedan pendientes, a cargo del chofer.</p>"),
    );
  if (enNombreDelChofer.value)
    partes.push(
      `<p>Lo recibes en nombre del chofer. Motivo: ${escapeHtml(motivoLimpio.value)}</p>`,
    );
  partes.push("<p>Desde este momento Transportación responde por lo recibido.</p>");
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
    await recepcionSedeService.recibir({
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
      token: via.value === VIAS_RECEPCION_SEDE.qr ? token.value : null,
      motivo: enNombreDelChofer.value ? motivoLimpio.value : null,
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Recibido. Trámite y Archivo fue avisado.", "success");
    notifyNotificationsChanged();
    router.push(BANDEJA);
  } catch (e) {
    // El mensaje del servidor, tal cual ("ya lo confirmó {nombre}", el QR venció…). Lo marcado
    // no se toca. Un 409 o un 400 es que algo cambió: se recarga para ver lo que queda.
    error.value = e.userMessage || "No fue posible registrar la recepción.";
    const status = e.response?.status;
    // 403: no puede recibirla (sin permiso o su propia entrega): no hay nada que reintentar.
    if (status === 403) {
      bloqueo.value = error.value;
      error.value = "";
      envios.value = [];
    } else if (status === 409 || status === 400) await cargar({ conservarError: true, status });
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

// La misma pantalla puede abrirse con otro QR u otros envíos sin desmontarse.
watch(
  () => route.fullPath,
  () => {
    // El ajuste de la URL que hace la propia pantalla no es otra entrega: ya está cargada.
    if (urlPropia) {
      urlPropia = false;
      return;
    }
    error.value = "";
    for (const id of Object.keys(dejados)) delete dejados[id];
    cargar();
  },
  { immediate: true },
);
</script>

<template>
  <div class="recibir-chofer">
    <PageHeader
      title="Recibir del chofer"
      subtitle="Revisa lo que el chofer dejó en la sede y confirma que lo recibiste"
    >
      <router-link v-if="puedeRecibir" :to="BANDEJA" class="btn btn-ghost">
        <ArrowLeft :size="15" /> Volver a la bandeja
      </router-link>
    </PageHeader>

    <div v-if="cargando" class="page-loading">Cargando la entrega del chofer…</div>

    <!-- QR de un solo uso: lo está recibiendo otra persona, o este usuario no puede recibirlo.
         El mensaje del servidor tal cual; ni motivo ni otra vía. -->
    <BaseCard v-else-if="bloqueo">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> {{ bloqueo }}
      </p>
      <button type="button" class="btn btn-primary boton-grande" @click="volver">
        <ArrowLeft :size="18" /> Volver
      </button>
    </BaseCard>

    <!-- El QR venció: el lote sigue pendiente, pero se recibe desde la bandeja. -->
    <BaseCard v-else-if="vencido">
      <p class="aviso" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" /> El código venció: recíbelo desde la bandeja.
      </p>
      <router-link :to="BANDEJA" class="btn btn-primary boton-grande">Ir a la bandeja</router-link>
    </BaseCard>

    <BaseCard v-else-if="!envios.length">
      <p class="aviso" role="alert">
        {{
          error ||
          (token || pedidos.length
            ? respaldo
              ? "Este envío ya no está en tránsito: si el chofer marcó la entrega, recíbelo desde la bandeja."
              : "Ninguno de estos envíos sigue esperando que lo recibas."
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
          </dl>
          <!-- Solo informa: si no es quien lo tomó, el servidor rechazará la confirmación. -->
          <p v-if="tomadoPor" class="aviso info aviso-tomado">
            Lo está recibiendo {{ tomadoPor }}.
          </p>
          <p class="aviso info">
            Todo empieza como Recibido. Cambia solo lo que no llegó bien: Incompleto si le falta
            algo (la fuente, el cargador), Dañado si llegó roto, Falta si no está.
          </p>
        </BaseCard>

        <BaseCard v-if="enNombreDelChofer" title="Recibir en nombre del chofer">
          <label for="motivo-respaldo" class="etiqueta">¿Por qué no lo marcó el chofer?</label>
          <textarea
            id="motivo-respaldo"
            v-model="motivo"
            class="motivo"
            rows="2"
            :maxlength="MOTIVO_MAXIMO"
            placeholder="Ej.: se le descargó el teléfono"
            :aria-invalid="motivoTocado && !motivoValido"
            aria-describedby="motivo-ayuda"
            @blur="motivoTocado = true"
          />
          <small id="motivo-ayuda" :class="{ falta: motivoTocado && !motivoValido }"
            >Obligatorio: de {{ reglas.minCaracteresMotivo }} a {{ MOTIVO_MAXIMO }} caracteres.
            Queda en el registro.</small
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
          <p v-if="dejado(envio)" class="nota-dejado">
            No se recibe ahora: queda pendiente, a cargo del chofer, y se recibe desde la bandeja
            cuando llegue.
          </p>
          <template v-else>
            <p v-if="!envio.equipos?.length" class="vacio">No tiene equipos por verificar.</p>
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
  </div>
</template>

<style scoped>
/* La cabecera del layout general mide 68 px: el panel fijo queda justo debajo. */
.recibir-chofer {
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
/* Mismos tonos que los avisos de las pantallas del teléfono (pantalla-movil.css). */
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
.aviso.info.aviso-tomado {
  margin-bottom: 10px;
  font-weight: 600;
}
.acciones-vacio {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}
.vacio {
  margin: 0;
  color: var(--muted);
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
.recibir-chofer :deep(.card-header) {
  flex-wrap: wrap;
  gap: 0 12px;
  padding-block: 6px;
}
.nota-dejado {
  margin: 0;
  color: var(--muted);
}
/* Blanco táctil cómodo para el teléfono de flota. */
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
