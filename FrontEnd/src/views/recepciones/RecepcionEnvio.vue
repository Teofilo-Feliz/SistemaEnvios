<script setup>
import { computed, onMounted, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ArrowLeft, CheckCircle2, Eye, TriangleAlert } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import LoadingSpinner from "@/components/common/LoadingSpinner.vue";
import { envioService } from "@/services/envioService";
import { catalogoService } from "@/services/catalogoService";
import { filas } from "@/services/paginacion";
import { equipoService } from "@/services/equipoService";
import { recepcionService } from "@/services/recepcionService";
import { useUiStore } from "@/stores/uiStore";
import Swal from "sweetalert2";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { isInternalTransport } from "@/utils/transport";
import {
  esEntregaDeTramite,
  esRecepcionDelChoferEnFilial,
  rutaRecibirDeTramite,
  rutaRecibirDelChoferEnFilial,
} from "@/config/vistasTecnologia";
import { MAX_CARACTERES_MOTIVO, useReglasStore } from "@/stores/reglasStore";

// Estados de RecepcionEquipo en el backend (EstadoRecepcionEquipoEnum).
const VERIFICADO = 2;
const CON_INCIDENCIA = 3;

const route = useRoute();
const router = useRouter();
const ui = useUiStore();

const loading = ref(true);
const saving = ref(false);
const error = ref("");
const shipment = ref(null);
const items = ref([]);
const locations = ref([]);
const envioId = Number(route.params.envioId);

const locationName = (id) =>
  locations.value.find((x) => x.ubicacionId === id)?.nombre || (id ? `Ubicación #${id}` : "—");
const origen = computed(() => locationName(shipment.value?.ubicacionOrigenId));
const destino = computed(() => locationName(shipment.value?.ubicacionDestinoId));
const descripcion = computed(
  () => shipment.value?.observaciones?.trim() || "El envío no trae descripción.",
);
const sinDescripcion = computed(() => !shipment.value?.observaciones?.trim());

const conIncidencia = computed(() => items.value.some((x) => x.estado === CON_INCIDENCIA));
// Misma regla que VerificarEquipoRequestValidator: sin comentario no se documenta la incidencia.
const sinComentario = computed(() =>
  // Con incidencia siempre; y un faltante reportado que se da por conforme, también (el backend lo exige).
  items.value.filter((x) => (x.estado === CON_INCIDENCIA || x.faltante) && !x.observaciones.trim()),
);
// Una recepción ya cerrada no se vuelve a completar. El backend lo rechaza con "La recepción ya
// fue completada", pero para entonces el usuario ya pulsó y recibió un error por hacer algo que
// la pantalla le ofrecía. Se comprueba aquí para que no llegue a ofrecerlo: la lista de la filial
// ya no trae esos envíos, pero a esta pantalla también se llega por URL directa.
const recepcionCerrada = ref(false);
const puedeCompletar = computed(
  () => !recepcionCerrada.value && items.value.length > 0 && sinComentario.value.length === 0,
);

const resumen = computed(() =>
  conIncidencia.value
    ? `${items.value.filter((x) => x.estado === CON_INCIDENCIA).length} de ${items.value.length} equipos con incidencia`
    : `${items.value.length} equipos conformes`,
);

// Estados finales de la recepción, tal como los emite el API (JsonStringEnumConverter).
const RECEPCION_CERRADA = ["Completada", "CompletadaConIncidencia"];

// Respaldo sin Trámite y Archivo: un envío institucional hacia Tecnología que sigue en
// Transportación (RECIBIDO_TRANSPORTACION) le toca recogerlo a Trámite. Tecnología puede recibirlo
// igual, pero el servidor exige el motivo (MotivoSinTramite, del mínimo configurado a 500 caracteres ya
// recortado) y avisa
// a Trámite. Se pregunta al abrir la pantalla, antes de verificar nada; se envía al crear la
// recepción. Es la misma condición que EsRespaldoSinTramite en RecepcionService: los datos están
// en el detalle del envío, así que no hace falta esperar al error del servidor para saberlo.
// El mínimo lo fija el superadministrador (Configuración › Límites de operación).
const reglas = useReglasStore().reglas;
const MOTIVO_MAX = MAX_CARACTERES_MOTIVO;
const motivoSinTramite = ref("");
const esHaciaTecnologia = (direccion) => direccion === 1 || direccion === "HaciaTecnologia";

async function pedirMotivoSinTramite(numeroEnvio) {
  const { isConfirmed, value } = await Swal.fire({
    title: "Este envío no lo ha recogido Trámite y Archivo",
    html:
      `<p>El envío <strong>${escapeHtml(numeroEnvio)}</strong> sigue en Transportación. Recíbelo ` +
      `directamente solo si Trámite y Archivo no puede recogerlo; se le avisará con tu motivo.</p>`,
    icon: "warning",
    input: "textarea",
    inputPlaceholder: "Motivo (obligatorio). Ej.: Trámite no tiene personal hoy y el equipo urge",
    inputAttributes: { maxlength: String(MOTIVO_MAX) },
    showCancelButton: true,
    confirmButtonText: "Continuar con la recepción",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#6b7c87",
    inputValidator: (v) => {
      const largo = v?.trim().length ?? 0;
      const minimo = reglas.minCaracteresMotivo;
      if (largo < minimo) return `Indica el motivo (mínimo ${minimo} caracteres).`;
      if (largo > MOTIVO_MAX) return `El motivo no puede pasar de ${MOTIVO_MAX} caracteres.`;
      return undefined;
    },
  });
  return isConfirmed ? value.trim() : null;
}

// Cancelar el motivo es no recibir: se vuelve a donde se vino sin haber creado nada.
function salir() {
  if (window.history.state?.back) router.back();
  else router.push("/tecnologia/revision");
}

async function load() {
  loading.value = true;
  error.value = "";
  recepcionCerrada.value = false;
  let pedirMotivo = false;
  try {
    const [{ data: envio }, asociacionesPagina, ubicaciones, recepcion, estados] =
      await Promise.all([
        envioService.get(envioId),
        envioService.equipment(envioId, { pageSize: 100 }),
        catalogoService.allLocations(),
        // Todavía no existe mientras nadie haya empezado a recibir, y eso es lo normal, no un fallo.
        envioService.reception(envioId).catch(() => null),
        catalogoService.allStates(),
      ]);
    const codigoEstado = estados.find((x) => x.estadoEnvioId === envio.estadoEnvioId)?.codigo;
    // Lo que entregó Trámite y Archivo se confirma en "Recibir de Trámite", con el envío ya marcado:
    // el servidor rechaza aquí crear, verificar o completar su recepción. Se redirige antes de pedir
    // nada (ni el motivo del respaldo) y sin pintar la pantalla; se espera a la navegación para que
    // el `finally` no la deje ver un instante. Aunque tuviera una recepción a medias, la vista nueva
    // la continúa. A este enlace se llega desde marcadores, el historial o una URL vieja.
    if (esEntregaDeTramite(codigoEstado, envio))
      return await router.replace(rutaRecibirDeTramite(envioId));
    // Igual lo que el chofer trae a la filial: se recibe en "Recibir envíos" de la filial, con
    // su QR o su código, o sin ellos con motivo (RecepcionService.EsDelChofer lo rechaza aquí).
    if (esRecepcionDelChoferEnFilial(codigoEstado, envio))
      return await router.replace(rutaRecibirDelChoferEnFilial(envioId));
    shipment.value = envio;
    locations.value = ubicaciones;
    recepcionCerrada.value = RECEPCION_CERRADA.includes(recepcion?.data?.estadoRecepcion);
    // Si la recepción ya existe, el motivo se dio al crearla: no se vuelve a pedir.
    pedirMotivo =
      !recepcion &&
      codigoEstado === "RECIBIDO_TRANSPORTACION" &&
      esHaciaTecnologia(envio.direccion) &&
      isInternalTransport(envio.estrategiaTransporte);
    items.value = await Promise.all(
      filas(asociacionesPagina).map(async (asociacion) => {
        const { data: equipo } = await equipoService.get(asociacion.equipoId);
        return {
          envioEquipoId: asociacion.envioEquipoId,
          ticket: asociacion.numeroTicket,
          notaEnvio: asociacion.observaciones,
          marca: equipo.marca,
          modelo: equipo.modelo,
          numeroSerie: equipo.numeroSerie,
          codigoActivo: equipo.codigoActivo,
          // Reportado como faltante en un cambio de chofer: arranca con incidencia, para que un
          // clic de rutina no lo dé por recibido. Si apareció, se cambia a Conforme explicándolo.
          faltante: asociacion.reportadoFaltante === true,
          // Reportado dañado antes de llegar (Trámite al recoger, o en el camino): también arranca
          // con incidencia. Si está bien, se cambia a Conforme.
          danado: asociacion.reportadoDanado === true && asociacion.reportadoFaltante !== true,
          // Recogido incompleto por Trámite y Archivo (le faltaba la fuente, el cargador…): llegó,
          // pero arranca con incidencia y dice qué le falta.
          incompleto:
            asociacion.reportadoFaltante === true ? "" : asociacion.detalleIncompleto || "",
          estado:
            asociacion.reportadoFaltante ||
            asociacion.reportadoDanado ||
            (asociacion.detalleIncompleto && asociacion.reportadoFaltante !== true)
              ? CON_INCIDENCIA
              : VERIFICADO,
          observaciones: asociacion.reportadoFaltante
            ? "No llegó: se reportó como faltante en el camino."
            : asociacion.reportadoDanado
              ? "Se reportó dañado antes de llegar."
              : asociacion.detalleIncompleto
                ? `Llegó incompleto. ${asociacion.detalleIncompleto}.`
                : "",
        };
      }),
    );
  } catch (exception) {
    error.value = exception.userMessage || "No fue posible cargar el envío.";
    pedirMotivo = false;
  } finally {
    loading.value = false;
  }

  if (pedirMotivo) {
    const motivo = await pedirMotivoSinTramite(shipment.value.numeroEnvio);
    if (motivo === null) return salir();
    motivoSinTramite.value = motivo;
  }
}

async function completar() {
  if (!puedeCompletar.value) return;
  const texto = conIncidencia.value
    ? "El envío quedará como <strong>Recibido por Tecnología con incidencia</strong>. Es un estado final: no admite cambios posteriores."
    : "El envío quedará como <strong>Recibido por Tecnología</strong>. Es un estado final: no admite cambios posteriores.";
  if (
    !(await confirmAction({
      title: "Completar recepción",
      html: `<p>${texto}</p>`,
      confirmText: "Completar recepción",
    }))
  )
    return;

  saving.value = true;
  try {
    let recepcionId;
    try {
      recepcionId = (await envioService.reception(envioId)).data.recepcionId;
    } catch {
      recepcionId = (
        await recepcionService.create({
          envioId,
          // Solo viaja en el respaldo; en los demás casos el servidor lo ignora igual.
          motivoSinTramite: motivoSinTramite.value || null,
        })
      ).data;
    }

    for (const item of items.value) {
      try {
        await recepcionService.verify(recepcionId, {
          envioEquipoId: item.envioEquipoId,
          estado: item.estado,
          observaciones: item.observaciones.trim() || null,
        });
      } catch (exception) {
        // 409 aquí significa que ese equipo ya se había verificado en un intento previo.
        // El resto de los conflictos vuelve a aparecer al completar, así que no se ocultan.
        if (exception.response?.status !== 409) throw exception;
      }
    }

    await recepcionService.complete(recepcionId);
    ui.notify(
      conIncidencia.value
        ? "Recepción completada con incidencia. El envío quedó recibido por Tecnología."
        : "Recepción completada. El envío quedó recibido por Tecnología.",
      "success",
    );
    router.push(`/envios/${envioId}`);
  } catch (exception) {
    ui.notify(exception.userMessage || "No fue posible completar la recepción.", "error");
  } finally {
    saving.value = false;
  }
}

onMounted(load);
</script>

<template>
  <div>
    <PageHeader
      title="Recepción de equipos"
      :subtitle="shipment ? `Envío ${shipment.numeroEnvio}` : 'Verificación de equipos'"
    >
      <button class="btn btn-ghost" type="button" @click="router.back()">
        <ArrowLeft :size="15" /> Volver
      </button>
    </PageHeader>

    <BaseCard v-if="error" class="error-banner">{{ error }}</BaseCard>
    <LoadingSpinner v-else-if="loading" />

    <template v-else>
      <BaseCard v-if="shipment" title="Envío">
        <div class="reception-summary">
          <dl>
            <div>
              <dt>Número</dt>
              <dd>{{ shipment.numeroEnvio }}</dd>
            </div>
            <div>
              <dt>Origen</dt>
              <dd>{{ origen }}</dd>
            </div>
            <div>
              <dt>Destino</dt>
              <dd>{{ destino }}</dd>
            </div>
            <div>
              <dt>Transporte</dt>
              <dd>{{ shipment.nombreTipoTransporte || "Sin indicar" }}</dd>
            </div>
            <div>
              <dt>Equipos</dt>
              <dd>{{ items.length }}</dd>
            </div>
          </dl>
          <button
            class="btn btn-ghost"
            type="button"
            title="Ver detalle"
            @click="router.push(`/envios/${envioId}`)"
          >
            <Eye :size="15" /> Ver detalle
          </button>
        </div>
        <p class="reception-description" :class="{ empty: sinDescripcion }">
          <span>Descripción</span>{{ descripcion }}
        </p>
        <p v-if="motivoSinTramite" class="reception-description">
          <span>Recibido sin Trámite y Archivo · motivo</span>{{ motivoSinTramite }}
        </p>
      </BaseCard>

      <BaseCard v-if="!items.length">
        Este envío no tiene equipos asociados, así que no puede completarse la recepción.
      </BaseCard>

      <template v-else>
        <BaseCard title="Verificación de equipos" :padded="false">
          <ul class="reception-list">
            <li v-for="item in items" :key="item.envioEquipoId" class="reception-item">
              <div class="reception-item-head">
                <div>
                  <strong>{{ item.marca }} {{ item.modelo }}</strong>
                  <small
                    >Ticket {{ item.ticket }} · Serial {{ item.numeroSerie || "—" }} · Activo
                    {{ item.codigoActivo || "—" }}</small
                  >
                  <small v-if="item.notaEnvio" class="reception-note">{{ item.notaEnvio }}</small>
                  <small v-if="item.faltante" class="reception-faltante"
                    >Reportado como faltante en el camino. Si llegó, márcalo Conforme y explica cómo
                    apareció.</small
                  >
                  <small v-if="item.danado" class="reception-faltante"
                    >Reportado como dañado antes de llegar. Revísalo: si está bien, márcalo
                    Conforme.</small
                  >
                  <small v-if="item.incompleto" class="reception-faltante"
                    >{{ item.incompleto }}. Si llegó completo, márcalo Conforme.</small
                  >
                </div>
                <div class="reception-choice">
                  <label :class="{ active: item.estado === VERIFICADO }">
                    <input v-model="item.estado" type="radio" :value="VERIFICADO" />
                    <CheckCircle2 :size="15" /> Conforme
                  </label>
                  <label :class="{ active: item.estado === CON_INCIDENCIA, warn: true }">
                    <input v-model="item.estado" type="radio" :value="CON_INCIDENCIA" />
                    <TriangleAlert :size="15" /> Con incidencia
                  </label>
                </div>
              </div>
              <div
                v-if="item.estado === CON_INCIDENCIA || item.faltante"
                class="reception-incident"
              >
                <label :for="`obs-${item.envioEquipoId}`">{{
                  item.estado === CON_INCIDENCIA
                    ? "Descripción de la incidencia"
                    : "¿Cómo apareció? (obligatorio)"
                }}</label>
                <textarea
                  :id="`obs-${item.envioEquipoId}`"
                  v-model="item.observaciones"
                  rows="2"
                  maxlength="2000"
                  placeholder="Qué se encontró: daño físico, faltante, no enciende…"
                ></textarea>
                <p v-if="!item.observaciones.trim()" class="reception-required">
                  Obligatorio para registrar la incidencia.
                </p>
              </div>
            </li>
          </ul>
        </BaseCard>

        <BaseCard>
          <div class="reception-footer">
            <div>
              <strong :class="conIncidencia ? 'tone-warn' : 'tone-ok'">
                {{ conIncidencia ? "Recibido con incidencia" : "Recibido" }}
              </strong>
              <small>{{ resumen }}</small>
              <small v-if="sinComentario.length" class="reception-required">
                Falta describir {{ sinComentario.length }}
                {{ sinComentario.length === 1 ? "incidencia" : "incidencias" }}.
              </small>
              <small v-if="recepcionCerrada" class="reception-required">
                Esta recepción ya se completó. El envío quedó cerrado y no admite cambios.
              </small>
            </div>
            <button
              v-if="!recepcionCerrada"
              class="btn btn-primary"
              type="button"
              :disabled="!puedeCompletar || saving"
              @click="completar"
            >
              {{ saving ? "Completando…" : "Completar recepción" }}
            </button>
          </div>
        </BaseCard>
      </template>
    </template>
  </div>
</template>

<style scoped>
.reception-summary {
  display: flex;
  flex-wrap: wrap;
  gap: 14px 24px;
  align-items: flex-start;
  justify-content: space-between;
}
.reception-summary dl {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 28px;
  margin: 0;
}
.reception-summary dt {
  font-size: 0.72rem;
  text-transform: uppercase;
  letter-spacing: 0.06em;
  font-weight: 600;
  color: var(--text-muted, #6b7c87);
}
.reception-summary dd {
  margin: 2px 0 0;
  font-size: 0.92rem;
  font-weight: 600;
}
.reception-description {
  margin: 14px 0 0;
  padding: 11px 13px;
  background: var(--surface-sunk, #f4f6f8);
  border-left: 3px solid var(--border, #d5dee2);
  border-radius: 0 6px 6px 0;
  font-size: 0.9rem;
  line-height: 1.55;
  white-space: pre-line;
}
.reception-description span {
  display: block;
  font-size: 0.72rem;
  text-transform: uppercase;
  letter-spacing: 0.06em;
  font-weight: 600;
  color: var(--text-muted, #6b7c87);
  margin-bottom: 3px;
}
.reception-description.empty {
  color: var(--text-muted, #6b7c87);
  font-style: italic;
}
.reception-list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.reception-item {
  padding: 14px 18px;
  border-bottom: 1px solid var(--border, #e1e6ee);
}
.reception-item:last-child {
  border-bottom: none;
}
.reception-item-head {
  display: flex;
  flex-wrap: wrap;
  gap: 12px 20px;
  align-items: flex-start;
  justify-content: space-between;
}
.reception-item-head small {
  display: block;
  color: var(--text-muted, #6b7c87);
  font-size: 0.8rem;
  margin-top: 2px;
}
.reception-note {
  font-style: italic;
}
.reception-faltante {
  color: #8a1c22;
  font-weight: 600;
}
.reception-choice {
  display: flex;
  gap: 8px;
  flex: none;
}
.reception-choice label {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 7px 12px;
  border: 1px solid var(--border, #d5dee2);
  border-radius: 6px;
  font-size: 0.84rem;
  cursor: pointer;
  user-select: none;
}
.reception-choice input {
  margin: 0;
}
.reception-choice label.active {
  border-color: #2c6a46;
  background: #eaf4ee;
  color: #1f4d33;
  font-weight: 600;
}
.reception-choice label.warn.active {
  border-color: #a6341d;
  background: #f8e9e4;
  color: #8a2a17;
}
.reception-incident {
  margin-top: 12px;
}
.reception-incident label {
  display: block;
  font-size: 0.78rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  font-weight: 600;
  color: var(--text-muted, #6b7c87);
  margin-bottom: 5px;
}
.reception-incident textarea {
  width: 100%;
  padding: 9px 11px;
  border: 1px solid var(--border, #d5dee2);
  border-radius: 6px;
  font: inherit;
  font-size: 0.88rem;
  resize: vertical;
}
.reception-required {
  color: #a6341d;
  font-size: 0.78rem;
  margin: 5px 0 0;
}
.reception-footer {
  display: flex;
  flex-wrap: wrap;
  gap: 14px;
  align-items: center;
  justify-content: space-between;
}
.reception-footer small {
  display: block;
  color: var(--text-muted, #6b7c87);
  font-size: 0.82rem;
  margin-top: 2px;
}
/* Serial, activo y notas pueden venir sin espacios: que corten en vez de ensanchar la fila. */
.reception-item-head > div:first-child {
  min-width: 0;
  overflow-wrap: anywhere;
}
.reception-summary dd,
.reception-description {
  overflow-wrap: anywhere;
}
@media (max-width: 480px) {
  /* Las dos opciones ocupan la fila completa: blanco de toque más grande y sin desbordar. */
  .reception-choice {
    flex: 1 1 100%;
  }
  .reception-choice label {
    flex: 1 1 0;
    justify-content: center;
    min-height: 40px;
  }
  .reception-item {
    padding: 14px 12px;
  }
  .reception-footer > .btn {
    width: 100%;
  }
}
.tone-ok {
  color: #2c6a46;
}
.tone-warn {
  color: #a6341d;
}
</style>
